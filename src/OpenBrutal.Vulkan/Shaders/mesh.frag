#version 450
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
struct Group { vec4 lowFirst; vec4 highCount; vec4 tintFlags; };
struct Light { vec4 centerRadius; vec4 power; };
struct Proxy { vec4 centerRadius; vec4 colorEmitter; };
layout(std140,set=0,binding=1) uniform Lighting {
    vec4 eyeExposure;
    vec4 ambientCount;
    vec4 counts;
    Light lights[8];
    Proxy spheres[16];
    Group groups[32];
    vec4 vertices[864];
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

// Two-sided Moller-Trumbore intersections after a world-space slab test.
bool traceMeshes(vec3 p, vec3 ray, int flag, float limit, out vec3 tint) {
    bool found = false;
    vec3 inv = 1.0/mix(ray,vec3(1e-12),lessThan(abs(ray),vec3(1e-12)));
    for (int i=0; i<int(scene.counts.y); ++i) {
        Group g = scene.groups[i];
        if ((int(g.tintFlags.w) & flag) == 0) continue;
        vec3 a = (g.lowFirst.xyz-0.00001-p)*inv;
        vec3 b = (g.highCount.xyz+0.00001-p)*inv;
        vec3 lo = min(a,b), hi = max(a,b);
        if (max(max(lo.x,lo.y),max(lo.z,0.0)) > min(min(hi.x,hi.y),min(hi.z,limit))) continue;
        int start = 3*int(g.lowFirst.w);
        for (int j=start; j<start+3*int(g.highCount.w); j+=3) {
            vec3 origin = scene.vertices[j].xyz;
            vec3 e = scene.vertices[j+1].xyz-origin;
            vec3 f = scene.vertices[j+2].xyz-origin;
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
            if (t<=0.001 || t>=limit) continue;
            tint = g.tintFlags.rgb;
            if (flag == 2) return true;
            limit = t;
            found = true;
        }
    }
    return found;
}

float visibility(vec3 p, vec3 l, float distanceToLight, Light source, int self) {
    vec3 ignored;
    if (traceMeshes(p,l,2,distanceToLight,ignored)) return 0;
    float visible = 1.0;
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

vec3 reflection(vec3 p, vec3 ray, float rough, int self) {
    vec3 sky = environment(ray,rough);
    vec3 result = sky;
    float nearest = 1e20;
    for (int i=0; i<int(scene.counts.x); ++i) {
        if (i == self) continue;
        Proxy s = scene.spheres[i];
        vec3 offset = s.centerRadius.xyz - p;
        float t = dot(offset,ray);
        float r = s.centerRadius.w;
        vec3 side = offset-t*ray;
        float disc = r*r-dot(side,side);
        if (disc <= 0) continue;
        float hit = t-sqrt(disc);
        if (hit <= 0.001 || hit >= nearest) continue;
        nearest = hit;
        vec3 n = (hit*ray-offset)/r;
        vec3 bounce = s.colorEmitter.rgb;
        if (s.colorEmitter.a == 0) {
            vec3 incoming = scene.ambientCount.rgb;
            vec3 at = p + hit*ray;
            for (int j=0; j<int(scene.ambientCount.w); ++j) {
                Light source = scene.lights[j];
                vec3 delta = source.centerRadius.xyz - at;
                float d2 = max(dot(delta,delta),0.001);
                float diffuse = max(dot(n,delta*inversesqrt(d2)),0.0);
                incoming += source.power.rgb * diffuse/(3.14159265*d2);
            }
            bounce *= incoming;
        }
        result = mix(sky,bounce,smoothstep(0.0,rough,disc/(r*r)));
    }
    vec3 tint;
    if (traceMeshes(p,ray,4,nearest,tint)) result = tint;
    return mix(result,sky,rough*rough);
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
    sum += fresnel(f0,nv)*reflection(p,reflect(-v,n),rough,self)*(1.0-rough);
    vec3 hdr = sum * scene.eyeExposure.w;
    color = vec4(hdr/(1.0+hdr),base.a);
}
