#ifdef HARDWARE
#extension GL_EXT_ray_query : require
layout(set=0,binding=3) uniform accelerationStructureEXT world;
layout(std430,set=0,binding=4) readonly buffer Geometry { uint words[]; } mesh;
#endif
layout(set=0,binding=2) uniform sampler2D panorama;
struct Hit { float t; vec3 normal; vec3 tint; float mirror; float rough; float emission; vec2 uv; int instance; };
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
    mat4 inverseViewProjection;
    mat4 previousViewProjection;
    vec4 history;
    vec4 previousSpheres[16];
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

vec2 uvAt(uint start, uint index) {
    uint base = start+8*index+6;
    return uintBitsToFloat(uvec2(mesh.words[base],mesh.words[base+1]));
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
    vec2 st = rayQueryGetIntersectionBarycentricsEXT(query,true);
    vec2 uv = (1-st.x-st.y)*uvAt(start,mesh.words[first])+
              st.x*uvAt(start,mesh.words[first+1])+st.y*uvAt(start,mesh.words[first+2]);
    hit = Hit(rayQueryGetIntersectionTEXT(query,true),normal,scene.tree[slot].rgb,
              surface.z,surface.w,scene.tree[slot].w,uv,slot/2);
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
        for (int j=first; j<index; j+=6) {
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
            vec4 ab = scene.tree[j+4], ci = scene.tree[j+5];
            vec2 uv = (1-u-v)*ab.xy+u*ab.zw+v*ci.xy;
            hit = Hit(t,normalize(cross(e,f)),scene.tree[j+3].rgb,scene.tree[j+1].w,scene.tree[j+2].w,scene.tree[j+3].w,uv,int(ci.z));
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

bool closestMasked(int flag, vec3 p, vec3 ray, float rough, int self, out Hit hit, out int sphere, out float coverage) {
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
        hit = Hit(t,(t*ray-offset)/r,s.colorEmitter.rgb,max(0,-s.colorEmitter.a),0.1,max(s.colorEmitter.a,0),vec2(0),-1);
        sphere = i;
        coverage = smoothstep(0.0,rough,disc/(r*r));
    }
    if (traceMeshes(p,ray,flag,hit)) {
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
