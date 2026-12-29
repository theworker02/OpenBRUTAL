#version 450
layout(location=0) in vec3 position;
layout(location=1) in vec3 normal;
layout(location=2) in vec2 uv;
layout(location=0) out vec3 worldNormal;
layout(location=1) out vec2 texCoord;
layout(location=2) out vec3 worldPosition;
layout(push_constant) uniform Draw {
    mat4 mvp;
    vec4 normal0;
    vec4 normal1;
    vec4 normal2;
    vec4 light;
} drawData;
void main() {
    gl_Position = drawData.mvp * vec4(position, 1.0);
    mat3 normals = mat3(drawData.normal0.xyz, drawData.normal1.xyz, drawData.normal2.xyz);
    worldNormal = normals * normal;
    worldPosition = vec3(0);
    if (drawData.light.w < 0) {
        vec3 offset = vec3(drawData.normal0.w, drawData.normal1.w, drawData.normal2.w);
        worldPosition = transpose(inverse(normals)) * position + offset;
    }
    texCoord = uv;
}
