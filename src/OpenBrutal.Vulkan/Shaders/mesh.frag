#version 460
#ifdef HARDWARE
#extension GL_EXT_ray_query : require
layout(set=0,binding=3) uniform accelerationStructureEXT world;
layout(std430,set=0,binding=4) readonly buffer Geometry { uint words[]; } mesh;
#endif
layout(location=0) in vec3 worldNormal;
layout(location=1) in vec2 texCoord;
layout(set=0,binding=0) uniform sampler2D surfaceTexture;
layout(location=0) out vec4 color;
layout(push_constant) uniform Draw {
    mat4 mvp;
    vec4 normal0;
    vec4 normal1;
    vec4 normal2;
    vec4 light;
} drawData;
layout(location=2) in vec3 worldPosition;
layout(set=0,binding=2) uniform sampler2D panorama;
struct Hit { float t; vec3 normal; vec3 tint; float mirror; float rough; float emission; };
struct Light { vec4 centerRadius; vec4 power; };
struct Proxy { vec4 centerRadius; vec4 colorEmitter; };
layout(std430,set=0,binding=1) readonly buffer Lighting {
    vec4 eyeExposure;
    vec4 ambientCount;
    vec4 counts;
    Light lights[8];
    Proxy spheres[16];
    vec4 settings;
    vec4 path;
    vec4 tree[];
} scene;

vec3 environment(vec3 ray, float rough) {
    if (scene.counts.z == 0)
        return mix(vec3(0.012,0.023,0.05),vec3(0.32,0.46,0.70),max(ray.y,0.0));
    float longitude = dot(ray.xz,ray.xz) < 1e-12 ? 0 : atan(ray.z,ray.x);
    float lod = rough*(scene.counts.z-1);
    float margin = 0.5/float(textureSize(panorama,int(ceil(lod))).y);
    vec2 uv = vec2(0.5+(longitude+scene.counts.w)/6.2831853,
                   clamp(acos(clamp(ray.y,-1.0,1.0))/3.14159265,margin,1.0-margin));
    return textureLod(panorama,uv,lod).rgb;
}

#ifdef HARDWARE
vec3 vertexAt(uint start, uint index) {
    uint base = start+8*index;
    return uintBitsToFloat(uvec3(mesh.words[base],mesh.words[base+1],mesh.words[base+2]));
}

bool traceMeshes(vec3 p, vec3 ray, int flag, inout Hit hit) {
    if (hit.t <= 0.001) return false;
    rayQueryEXT query;
    uint mode = flag==2 ? gl_RayFlagsTerminateOnFirstHitEXT : gl_RayFlagsNoneEXT;
    rayQueryInitializeEXT(query,world,mode,uint(flag),p,0.001,ray,hit.t);
    while (rayQueryProceedEXT(query)) {}
    if (rayQueryGetIntersectionTypeEXT(query,true)==gl_RayQueryCommittedIntersectionNoneEXT) return false;
    if (flag==2) return true;
    int slot = 2*rayQueryGetIntersectionInstanceCustomIndexEXT(query,true);
    vec4 surface = scene.tree[slot+1];
    uint start = floatBitsToUint(surface.x);
    uint first = floatBitsToUint(surface.y)+3u*uint(rayQueryGetIntersectionPrimitiveIndexEXT(query,true));
    vec3 a = vertexAt(start,mesh.words[first]);
    vec3 b = vertexAt(start,mesh.words[first+1]);
    vec3 c = vertexAt(start,mesh.words[first+2]);
    mat3 inverseModel = mat3(rayQueryGetIntersectionWorldToObjectEXT(query,true));
    vec3 normal = normalize(transpose(inverseModel)*cross(b-a,c-a));
    hit = Hit(rayQueryGetIntersectionTEXT(query,true),normal,scene.tree[slot].rgb,
              surface.z,surface.w,scene.tree[slot].w);
    return true;
}
#else
// Two-sided Moller-Trumbore intersections after a world-space slab test.
bool traceMeshes(vec3 p, vec3 ray, int flag, inout Hit hit) {
    bool found = false;
    vec3 inv = 1.0/mix(ray,vec3(1e-12),lessThan(abs(ray),vec3(1e-12)));
    int index = 0;
    while (index < floatBitsToInt(scene.counts.y)) {
        vec4 low = scene.tree[index], high = scene.tree[index+1];
        vec3 a = (low.xyz-0.00001-p)*inv;
        vec3 b = (high.xyz+0.00001-p)*inv;
        vec3 lo = min(a,b), hi = max(a,b);
        int first = index+2;
        index = floatBitsToInt(low.w);
        if (max(max(lo.x,lo.y),max(lo.z,0.0)) > min(min(hi.x,hi.y),min(hi.z,hit.t))) continue;
        if (high.w == 0) { index = first; continue; }
        for (int j=first; j<index; j+=4) {
            vec3 origin = scene.tree[j].xyz;
            if ((int(scene.tree[j].w) & flag) == 0) continue;
            vec3 e = scene.tree[j+1].xyz-origin;
            vec3 f = scene.tree[j+2].xyz-origin;
            vec3 h = cross(ray,f);
            float det = dot(e,h);
            if (abs(det)<1e-8) continue;
            vec3 offset = p-origin;
            float u = dot(offset,h)/det;
            if (u<0 || u>1) continue;
            vec3 q = cross(offset,e);
            float v = dot(ray,q)/det;
            if (v<0 || u+v>1) continue;
            float t = dot(f,q)/det;
            if (t<=0.001 || t>=hit.t) continue;
            if (flag == 2) return true;
            hit = Hit(t,normalize(cross(e,f)),scene.tree[j+3].rgb,scene.tree[j+1].w,scene.tree[j+2].w,scene.tree[j+3].w);
            found = true;
        }
    }
    return found;
}

#endif

float visibility(vec3 p, vec3 l, float distanceToLight, Light source, int self) {
    float visible = 1.0;
    if (floatBitsToInt(scene.counts.y) != 0) {
        int taps = source.centerRadius.w > 0 ? int(scene.settings.y) : 1;
        vec3 u = normalize(cross(l,abs(l.y)<0.9 ? vec3(0,1,0) : vec3(1,0,0)));
        vec3 v = cross(l,u);
        int blocked = 0;
        for (int k=0; k<taps; ++k) {
            float theta = 2.399963*k;
            float radius = taps==1 ? 0 : source.centerRadius.w*sqrt((k+0.5)/taps);
            vec3 delta = distanceToLight*l + radius*(u*cos(theta)+v*sin(theta));
            Hit shadow;
            shadow.t = length(delta);
            if (traceMeshes(p,delta/shadow.t,2,shadow)) ++blocked;
        }
        if (blocked == taps) return 0;
        visible = 1.0-float(blocked)/taps;
    }
    for (int i=0; i<int(scene.counts.x); ++i) {
        if (i == self) continue;
        Proxy s = scene.spheres[i];
        float r = s.centerRadius.w;
        if (s.colorEmitter.a > 0 && distance(s.centerRadius.xyz,source.centerRadius.xyz) <= r) continue;
        vec3 offset = s.centerRadius.xyz - p;
        float along = dot(offset,l);
        if (along <= 0 || along >= distanceToLight) continue;
        float separation = length(offset - along*l);
        float spread = max(0.0001,source.centerRadius.w * along / distanceToLight);
        float coverage = 1.0 - smoothstep(abs(r-spread),max(r+spread,abs(r-spread)+0.0002),separation);
        visible *= 1.0 - coverage * min(1.0,r*r/(spread*spread));
    }
    return visible;
}

bool closest(vec3 p, vec3 ray, float rough, int self, out Hit hit, out int sphere, out float coverage) {
    hit.t = 1e20;
    sphere = -1;
    coverage = 1;
    for (int i=0; i<int(scene.counts.x); ++i) {
        if (i == self) continue;
        Proxy s = scene.spheres[i];
        vec3 offset = s.centerRadius.xyz-p;
        float along = dot(offset,ray);
        float r = s.centerRadius.w;
        vec3 side = offset-along*ray;
        float disc = r*r-dot(side,side);
        if (disc <= 0) continue;
        float t = along-sqrt(disc);
        if (t <= 0.001 || t >= hit.t) continue;
        hit = Hit(t,(t*ray-offset)/r,s.colorEmitter.rgb,max(0,-s.colorEmitter.a),0.1,max(s.colorEmitter.a,0));
        sphere = i;
        coverage = smoothstep(0.0,rough,disc/(r*r));
    }
    if (traceMeshes(p,ray,4,hit)) {
        sphere = -1;
        coverage = 1;
    }
    return hit.t < 1e20;
}

// Per-pixel sampler. An explicit seed keeps repeated renders reproducible.
float random01(inout uint state) {
    state ^= state << 13;
    state ^= state >> 17;
    state ^= state << 5;
    return float(state >> 8)*(1.0/16777216.0);
}

vec3 cosineDirection(vec3 n, inout uint state) {
    vec3 u = normalize(cross(n,abs(n.y)<0.9 ? vec3(0,1,0) : vec3(1,0,0)));
    float r2 = random01(state);
    float phi = random01(state)*6.2831853;
    return sqrt(r2)*(cos(phi)*u+sin(phi)*cross(n,u))+sqrt(1-r2)*n;
}

// Cosine-weighted hemisphere quadrature. A diffuse secondary hit sees the direct lights.
vec3 indirect(vec3 p, vec3 n, int self) {
    int samples = int(scene.settings.z);
    vec3 u = normalize(cross(n,abs(n.y)<0.9 ? vec3(0,1,0) : vec3(1,0,0)));
    vec3 v = cross(n,u);
    vec3 total = vec3(0);
    // Stable screen-space rotations break up aligned hemisphere sample boundaries.
    float rotation = 6.2831853*fract(52.982*fract(dot(gl_FragCoord.xy,vec2(0.06711056,0.00583715))));
    uint state = (uint(gl_FragCoord.x)+4096u*uint(gl_FragCoord.y)+1u)*747796405u;
    state = (state ^ floatBitsToUint(scene.path.y)) | 1u;
    if (scene.path.x > 1) rotation += random01(state)*6.2831853;
    for (int i=0; i<samples; ++i) {
        float r2 = (i+0.5)/samples;
        float angle = rotation+i*2.399963;
        vec3 ray = sqrt(r2)*(u*cos(angle)+v*sin(angle)) + n*sqrt(1-r2);
        vec3 origin = p;
        vec3 throughput = vec3(1);
        int skip = self;
        for (int depth=0; depth<int(scene.path.x); ++depth) {
            Hit hit;
            int sphere;
            float coverage;
            if (!closest(origin,ray,1,skip,hit,sphere,coverage)) {
                total += throughput*environment(ray,depth==0 ? 0.55 : 0.0);
                break;
            }
            if (sphere >= 0 && hit.emission > 0) {
                total += throughput*hit.tint;
                break;
            }
            origin += ray*hit.t;
            vec3 normal = faceforward(hit.normal,ray,hit.normal);
            vec3 irradiance = vec3(0);
            for (int j=0; j<int(scene.ambientCount.w); ++j) {
                Light source = scene.lights[j];
                vec3 delta = source.centerRadius.xyz-origin;
                float d = max(length(delta),0.001);
                vec3 l = delta/d;
                float cosine = dot(normal,l);
                if (cosine <= 0) continue;
                float radius = source.centerRadius.w;
                source.centerRadius.w = 0;
                float visible = visibility(origin,l,d,source,sphere);
                irradiance += source.power.rgb * (visible*cosine/(3.14159265*(d*d+radius*radius)));
            }
            total += throughput*hit.tint*(hit.emission+(1-hit.mirror)*irradiance);
            if (depth+1 >= int(scene.path.x)) break;
            // Sample a mixture of ideal mirror and Lambertian scattering.
            throughput *= clamp(hit.tint,vec3(0),vec3(1));
            float peak = max(throughput.r,max(throughput.g,throughput.b));
            if (peak <= 0.0) break;
            if (depth >= 1) {
                float survival = clamp(peak,0.05,0.95);
                if (random01(state) >= survival) break;
                throughput /= survival;
            }
            if (random01(state) < hit.mirror) ray = reflect(ray,normal);
            else ray = cosineDirection(normal,state);
            skip = sphere;
        }
    }
    return total*(scene.settings.w/float(samples));
}

vec3 reflection(vec3 p, vec3 ray, float rough, int self) {
    vec3 sum = vec3(0);
    float weight = 1;
    for (int depth=0; depth<int(scene.settings.x); ++depth) {
        vec3 sky = environment(ray,rough);
        Hit hit;
        int sphere;
        float coverage;
        if (!closest(p,ray,rough,self,hit,sphere,coverage)) {
            sum += weight*sky;
            break;
        }
        p += hit.t*ray;
        if (sphere >= 0 && scene.spheres[sphere].colorEmitter.a <= 0) {
            vec3 incoming = scene.ambientCount.rgb;
            for (int j=0; j<int(scene.ambientCount.w); ++j) {
                Light source = scene.lights[j];
                vec3 delta = source.centerRadius.xyz-p;
                float d2 = max(dot(delta,delta),0.001);
                float diffuse = max(dot(hit.normal,delta*inversesqrt(d2)),0.0);
                incoming += source.power.rgb * diffuse/(3.14159265*d2);
            }
            hit.tint *= incoming;
        }
        float factor = coverage*(1-rough*rough);
        float onward = depth+1 < int(scene.settings.x) ? hit.mirror : 0;
        sum += weight*((1-factor)*sky + factor*(1-onward)*hit.tint);
        weight *= factor*onward;
        if (weight < 0.001) break;
        ray = reflect(ray,hit.normal);
        rough = min(1,rough+hit.rough*0.35);
        self = sphere;
    }
    return sum;
}

vec3 fresnel(vec3 f0, float cosine) {
    return mix(f0,vec3(1),pow(clamp(1.0-cosine,0.0,1.0),5.0));
}
float mask(float c,float a2) {
    return 2.0*c/(c+sqrt(a2+(1.0-a2)*c*c));
}
vec3 direction(vec3 v) { return v*inversesqrt(max(dot(v,v),1e-12)); }

void main() {
    vec4 base = texture(surfaceTexture, texCoord);
    vec3 n = normalize(worldNormal);
    if (drawData.light.w >= 0) {
        float diffuse = max(dot(n, drawData.light.xyz), 0.0);
        float intensity = drawData.light.w + (1.0-drawData.light.w) * diffuse;
        color = vec4(base.rgb * intensity, base.a);
        return;
    }
    vec3 p = worldPosition;
    vec3 v = direction(scene.eyeExposure.xyz-p);
    if (drawData.light.w == -100) {
        color = vec4(environment(-v,0),1);
        return;
    }
    float rough = drawData.light.x;
    float metal = drawData.light.y;
    int self = int(-drawData.light.w)-2;
    float nv = clamp(dot(n,v),0.0001,1.0);
    vec3 f0 = mix(vec3(0.04),base.rgb,metal);
    vec3 sum = base.rgb*(scene.ambientCount.rgb+drawData.light.z);
    for (int i=0; i<int(scene.ambientCount.w); ++i) {
        Light light = scene.lights[i];
        vec3 delta = light.centerRadius.xyz-p;
        vec3 l = direction(delta);
        float nl = dot(n,l);
        if (nl <= 0) continue;
        float d2 = max(dot(delta,delta),0.0001);
        float radius = light.centerRadius.w;
        vec3 h = direction(l+v);
        float nh = clamp(dot(n,h),0.0,1.0);
        float a2 = min(1.0,rough*rough*rough*rough + radius*radius/(4.0*d2));
        float denom = nh*nh*(a2-1.0)+1.0;
        float distribution = a2/(3.14159265*denom*denom);
        vec3 f = fresnel(f0,dot(l,h));
        vec3 spec = f*(distribution*mask(nv,a2)*mask(nl,a2)/(4.0*nv*nl));
        vec3 diffuse = (1.0-f)*base.rgb*((1.0-metal)/3.14159265);
        float direct = nl*visibility(p,l,sqrt(d2),light,self)/(d2+radius*radius);
        sum += (diffuse+spec)*light.power.rgb*direct;
    }
    if (scene.settings.z > 0 && scene.settings.w > 0 && metal < 1)
        sum += base.rgb*(1-metal)*(1-fresnel(f0,nv))*indirect(p,n,self);
    sum += fresnel(f0,nv)*reflection(p,reflect(-v,n),rough,self)*(1.0-rough);
    vec3 hdr = sum * scene.eyeExposure.w;
    color = vec4(hdr/(1.0+hdr),base.a);
}
