#version 450
// One rectangle, two triangles, no vertex buffer.
layout(push_constant) uniform Push { vec4 rect; vec4 misc; } pc;   // rect: x, y, width, height in clip space
layout(location = 0) out vec2 uv;
const vec2 corners[6] = vec2[](vec2(0, 0), vec2(1, 0), vec2(1, 1), vec2(0, 0), vec2(1, 1), vec2(0, 1));
void main()
{
    uv = corners[gl_VertexIndex];
    gl_Position = vec4(pc.rect.xy + uv * pc.rect.zw, 0.0, 1.0);
}
