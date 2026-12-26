#version 450
// The picture is premultiplied, in sRGB gamma space.
// misc.x: 0 = write it as it is, 1 = the _SRGB format encodes, above = HDR10 with this many nits for white.
layout(push_constant) uniform Push { vec4 rect; vec4 misc; } pc;
layout(set = 0, binding = 0) uniform sampler2D picture;
layout(location = 0) in vec2 uv;
layout(location = 0) out vec4 result;

vec3 Linear(vec3 c) { return mix(pow((c + 0.055) / 1.055, vec3(2.4)), c / 12.92, lessThanEqual(c, vec3(0.04045))); }
vec3 Pq(vec3 y)                                                      // y = nits / 10000
{
    vec3 p = pow(clamp(y, 0.0, 1.0), vec3(0.1593017578125));
    return pow((0.8359375 + 18.8515625 * p) / (1.0 + 18.6875 * p), vec3(78.84375));
}
void main()
{
    vec4 p = texture(picture, uv);
    if (pc.misc.x > 0.5 && p.a > 0.0)
    {
        vec3 c = Linear(clamp(p.rgb / p.a, 0.0, 1.0));
        if (pc.misc.x > 1.5)
        {
            const mat3 toBt2020 = mat3(0.627403896, 0.069097289, 0.016391439,
                                       0.329283038, 0.919540395, 0.088013308,
                                       0.043313066, 0.011362316, 0.895595253);
            c = Pq(toBt2020 * c * (pc.misc.x / 10000.0));
        }
        p.rgb = c * p.a;
    }
    result = p;
}
