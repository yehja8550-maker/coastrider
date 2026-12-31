namespace CoastRider.Rendering;

/// <summary>Embedded GLSL 3.30 shaders so the project needs no asset files.</summary>
internal static class Shaders
{
    public const string LitVs = @"#version 330
in vec3 vertexPosition;
in vec3 vertexNormal;
uniform mat4 mvp;
uniform mat4 matModel;
uniform mat4 matNormal;
out vec3 wPos;
out vec3 wNormal;
void main() {
    wPos = vec3(matModel * vec4(vertexPosition, 1.0));
    wNormal = normalize(vec3(matNormal * vec4(vertexNormal, 0.0)));
    gl_Position = mvp * vec4(vertexPosition, 1.0);
}";

    // mode: 0 = lit solid, 1 = sea water, 2 = sky dome.
    // Output alpha is the bloom mask: 1.0 = glowing, 0.5 = normal (blending is off during the 3D pass).
    public const string LitFs = @"#version 330
in vec3 wPos;
in vec3 wNormal;
uniform vec4 colDiffuse;
uniform vec3 viewPos;
uniform vec3 sunDir;
uniform vec3 fogColor;
uniform float fogEnd;
uniform float emissive;
uniform int mode;
uniform float time;
uniform float scroll;
uniform int shadowsOn;
uniform mat4 lightVP;
uniform sampler2D shadowMap;
uniform float shadowTexel;
out vec4 finalColor;

float shadowFactor(vec3 n) {
    if (shadowsOn == 0) return 1.0;
    vec4 p = lightVP * vec4(wPos + n * 0.06, 1.0);
    vec3 c = p.xyz / p.w * 0.5 + 0.5;
    if (c.x < 0.0 || c.x > 1.0 || c.y < 0.0 || c.y > 1.0 || c.z > 1.0) return 1.0;
    float lit = 0.0;
    for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
            lit += (c.z - 0.0012 > texture(shadowMap, c.xy + vec2(x, y) * shadowTexel).r) ? 0.0 : 1.0;
    return lit / 9.0;
}

vec3 sky(vec3 d) {
    float h = clamp(d.y, 0.0, 1.0);
    vec3 c = mix(fogColor, vec3(0.45, 0.62, 0.85), smoothstep(0.0, 0.18, h));
    return mix(c, vec3(0.16, 0.28, 0.58), smoothstep(0.15, 0.75, h));
}

void main() {
    vec3 toCam = viewPos - wPos;
    float dist = length(toCam);
    if (mode == 2) {
        vec3 d = normalize(wPos - viewPos);
        vec3 c = sky(d);
        float s = dot(d, normalize(vec3(0.42, 0.13, -0.9)));
        c += vec3(1.0, 0.55, 0.25) * pow(max(s, 0.0), 40.0) * 0.5;
        float disc = smoothstep(0.9989, 0.9992, s);
        c = mix(c, vec3(1.0, 0.92, 0.65), disc);
        float cloud = sin(d.x * 9.0 + sin(d.z * 7.0)) * sin(d.y * 38.0 + d.x * 4.0);
        c = mix(c, vec3(1.0, 0.78, 0.68), smoothstep(0.55, 1.0, cloud) * smoothstep(0.03, 0.12, d.y) * (1.0 - smoothstep(0.2, 0.4, d.y)) * 0.6);
        finalColor = vec4(c, disc > 0.5 ? 1.0 : 0.5);
        return;
    }
    vec3 base = colDiffuse.rgb;
    vec3 n = normalize(wNormal);
    float spec = 0.0;
    if (mode == 1) {
        // Wave frequencies are multiples of 2pi/1000 so the floating-origin scroll wraps seamlessly.
        float z = wPos.z - scroll;
        float k = 6.2831853 / 1000.0;
        float a = sin(z * k * 90.0 + time * 1.7 + sin(wPos.x * 0.21));
        float b = sin(wPos.x * 0.55 - time * 2.1 + z * k * 40.0);
        n = normalize(vec3(b * 0.10, 1.0, a * 0.13));
        base += vec3(0.04, 0.07, 0.08) * (a * b);
        spec = pow(max(dot(reflect(-sunDir, n), normalize(toCam)), 0.0), 60.0) * 1.3;
    }
    float diff = max(dot(n, sunDir), 0.0) * shadowFactor(n);
    vec3 amb = mix(vec3(0.38, 0.34, 0.38), vec3(0.52, 0.58, 0.72), n.y * 0.5 + 0.5);
    vec3 c = base * (amb + vec3(1.0, 0.86, 0.66) * diff * 0.78) + vec3(1.0, 0.75, 0.45) * spec;
    c = mix(c, base * 1.25, emissive);
    float fog = smoothstep(fogEnd * 0.45, fogEnd, dist);
    c = mix(c, fogColor, fog);
    finalColor = vec4(c, (emissive > 0.5 && fog < 0.7) ? 1.0 : 0.5);
}";

    public const string DepthFs = @"#version 330
out vec4 finalColor;
void main() { finalColor = vec4(1.0); }";

    public const string BrightFs = @"#version 330
in vec2 fragTexCoord;
uniform sampler2D texture0;
uniform vec2 texel;
out vec4 finalColor;
void main() {
    vec3 sum = vec3(0.0);
    for (int x = -1; x <= 1; x += 2)
        for (int y = -1; y <= 1; y += 2) {
            vec4 s = texture(texture0, fragTexCoord + vec2(x, y) * texel);
            sum += s.rgb * step(0.9, s.a);
        }
    finalColor = vec4(sum * 0.25, 1.0);
}";

    public const string BlurFs = @"#version 330
in vec2 fragTexCoord;
uniform sampler2D texture0;
uniform vec2 dir;
out vec4 finalColor;
void main() {
    float w[5] = float[](0.227, 0.194, 0.121, 0.054, 0.016);
    vec3 c = texture(texture0, fragTexCoord).rgb * w[0];
    for (int i = 1; i < 5; i++) {
        c += texture(texture0, fragTexCoord + dir * float(i)).rgb * w[i];
        c += texture(texture0, fragTexCoord - dir * float(i)).rgb * w[i];
    }
    finalColor = vec4(c, 1.0);
}";

    public const string CompositeFs = @"#version 330
in vec2 fragTexCoord;
uniform sampler2D texture0;
uniform sampler2D bloomTex;
uniform vec2 texel;
uniform float sharpen;
uniform float glow;
out vec4 finalColor;
void main() {
    vec3 c = texture(texture0, fragTexCoord).rgb;
    if (sharpen > 0.0) {
        vec3 n = texture(texture0, fragTexCoord + vec2(texel.x, 0)).rgb + texture(texture0, fragTexCoord - vec2(texel.x, 0)).rgb
               + texture(texture0, fragTexCoord + vec2(0, texel.y)).rgb + texture(texture0, fragTexCoord - vec2(0, texel.y)).rgb;
        c = clamp(c + (c * 4.0 - n) * sharpen, 0.0, 1.0);
    }
    c += texture(bloomTex, fragTexCoord).rgb * glow;
    vec2 v = fragTexCoord - 0.5;
    c *= 1.0 - dot(v, v) * 0.28;
    finalColor = vec4(c, 1.0);
}";
}
