#version 450
struct Pixel { vec4 energy; vec4 position; vec4 normal; };
layout(std430,set=0,binding=6) readonly buffer Frame { Pixel pixels[]; };
layout(push_constant) uniform OutputSettings { vec4 settings; };
layout(location=0) out vec4 color;

void main() {
    ivec2 size = ivec2(settings.xy), p = ivec2(gl_FragCoord.xy);
    Pixel center = pixels[p.x+p.y*size.x];
    vec3 sum = center.energy.rgb;
    float total = 1;
    int radius = int(settings.w);
    // Cross-bilateral filter in linear light. Never feed filtered results back into history.
    if (center.position.w>0 && radius>0) {
        for (int y=-radius;y<=radius;y++)
        for (int x=-radius;x<=radius;x++) {
            ivec2 q = p+ivec2(x,y);
            if ((x==0 && y==0) || any(lessThan(q,ivec2(0))) || any(greaterThanEqual(q,size))) continue;
            Pixel other = pixels[q.x+q.y*size.x];
            if (other.position.w!=center.position.w || other.normal.w!=center.normal.w) continue;
            float tilt = max(0,1-dot(center.normal.xyz,other.normal.xyz));
            float plane = abs(dot(other.position.xyz-center.position.xyz,center.normal.xyz));
            vec3 delta = (other.energy.rgb-center.energy.rgb)/(vec3(0.25)+other.energy.rgb+center.energy.rgb);
            float w = exp(-0.25*(x*x+y*y)-50*tilt-100*plane-0.28*dot(delta,delta)*sqrt(center.energy.w));
            sum += other.energy.rgb*w;
            total += w;
        }
    }
    vec3 linear = sum*(settings.z/total);
    color = vec4(linear/(1+linear),1);
}
