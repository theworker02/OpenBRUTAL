#version 450
layout(location=0) in vec3 position;
layout(location=1) in vec3 normal;
layout(location=2) in vec2 uv;
layout(location=0) out vec3 worldNormal;
layout(location=1) out vec2 texCoord;
layout(push_constant) uniform Draw {
    mat4 mvp;
    vec4 normal0;
    vec4 normal1;
    vec4 normal2;
    vec4 light;
} drawData;
void main() {
    gl_Position = drawData.mvp * vec4(position, 1.0);
    worldNormal = mat3(drawData.normal0.xyz, drawData.normal1.xyz, drawData.normal2.xyz) * normal;
    texCoord = uv;
}
