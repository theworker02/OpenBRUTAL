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
void main() {
    vec4 base = texture(surfaceTexture, texCoord);
    float diffuse = max(dot(normalize(worldNormal), drawData.light.xyz), 0.0);
    float intensity = drawData.light.w + (1.0-drawData.light.w) * diffuse;
    color = vec4(base.rgb * intensity, base.a);
}
