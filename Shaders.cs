namespace CoastRider.Rendering;

/// <summary>Embedded GLSL 3.30 shaders so the project needs no asset files.</summary>
internal static class Shaders
{
    // One vertex stage serves immediate draws (matModel + mvp) and instanced batches
    // (instanceTransform + view/projection in mvp). mode 4 = heightmap terrain, displaced here.
    public const string LitVs = @"#version 330
in vec3 vertexPosition;
in vec3 vertexNormal;
in mat4 instanceTransform;
uniform mat4 mvp;
uniform mat4 matModel;
uniform int instanced;
uniform int mode;
uniform float scroll;
out vec3 wPos;
out vec3 wNormal;
out vec3 lPos;
out float tHeight;

// Sea-side beach and dunes. x = lateral road metres, s = road metres modulo 1000 (every term repeats each 1000 m).
float terrainH(float x, float s) {
    float k = 6.2831853 / 1000.0;
    float beach = -0.55 - 1.45 * smoothstep(10.0, 24.0, x) - 1.1 * smoothstep(20.0, 30.0, x);
    float dunes = 0.55 * sin(s * k * 8.0 + sin(x * 0.22) * 1.7)
                + 0.22 * sin(s * k * 40.0 + x * 0.9) * sin(s * k * 24.0 - x * 0.5);
    float amp = smoothstep(12.0, 17.0, x) * (1.0 - 0.6 * smoothstep(18.0, 26.0, x));
    return beach + dunes * amp;
}

void main() {
    lPos = vertexPosition;
    mat4 model = instanced == 1 ? instanceTransform : matModel;
    vec3 local = vertexPosition;
    vec3 n = vec3(0.0, 1.0, 0.0);
    tHeight = 0.0;
    if (mode == 4) {
        float s = scroll - (model * vec4(vertexPosition, 1.0)).z;
        float h = terrainH(vertexPosition.x, s);
        float e = 0.35;
        float dhdx = (terrainH(vertexPosition.x + e, s) - h) / e;
        float dhds = (terrainH(vertexPosition.x, s + e) - h) / e;
        n = normalize(vec3(-dhdx, 1.0, dhds));
        local.y += h;
        tHeight = h;
    }
    wPos = (model * vec4(local, 1.0)).xyz;
    wNormal = mode == 4 ? n : normalize(mat3(transpose(inverse(model))) * vertexNormal);
    gl_Position = instanced == 1 ? mvp * model * vec4(local, 1.0) : mvp * vec4(local, 1.0);
}";

    // mode: 0 = lit solid, 1 = sea water, 2 = sky dome, 3 = contact-shadow blob, 4 = beach terrain.
    // Output alpha is the bloom mask: 1.0 = glowing, 0.5 = normal (blending is off during the 3D pass).
    public const string LitFs = @"#version 330
in vec3 wPos;
in vec3 wNormal;
in vec3 lPos;
in float tHeight;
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
uniform int volSteps;
uniform float fogDensity;
out vec4 finalColor;

// Percentage-closer filtering over a 5x5 kernel with a slope-scaled depth bias.
float shadowFactor(vec3 n) {
    if (shadowsOn == 0) return 1.0;
    float ndl = clamp(dot(n, sunDir), 0.0, 1.0);
    vec4 p = lightVP * vec4(wPos + n * 0.05, 1.0);
    vec3 c = p.xyz / p.w * 0.5 + 0.5;
    if (c.x < 0.0 || c.x > 1.0 || c.y < 0.0 || c.y > 1.0 || c.z > 1.0) return 1.0;
    float bias = 0.0008 + 0.0022 * (1.0 - ndl);
    float lit = 0.0;
    for (int x = -2; x <= 2; x++)
        for (int y = -2; y <= 2; y++) {
            float d = texture(shadowMap, c.xy + vec2(x, y) * shadowTexel * 1.25).r;
            lit += (c.z - bias > d) ? 0.0 : 1.0;
        }
    return lit / 25.0;
}

// Single shadow-map tap, used by the light-shaft ray march.
float shadowTap(vec3 p) {
    vec4 q = lightVP * vec4(p, 1.0);
    vec3 c = q.xyz / q.w * 0.5 + 0.5;
    if (c.x < 0.0 || c.x > 1.0 || c.y < 0.0 || c.y > 1.0 || c.z > 1.0) return 1.0;
    return (c.z - 0.0015 > texture(shadowMap, c.xy).r) ? 0.0 : 1.0;
}

// Single-scatter approximation: Rayleigh blue over the dome, Henyey-Greenstein Mie halo around the sun,
// warm haze towards the horizon. Used for the sky and for aerial perspective on distant geometry.
vec3 atmosphere(vec3 d) {
    float h = clamp(d.y, 0.0, 1.0);
    float cosS = clamp(dot(d, sunDir), -1.0, 1.0);
    float rayleigh = 0.75 * (1.0 + cosS * cosS);
    float g = 0.8;
    float mie = (1.0 - g * g) / pow(1.0 + g * g - 2.0 * g * cosS, 1.5);
    float horizon = pow(1.0 - h, 3.0);
    vec3 zenith = vec3(0.16, 0.30, 0.62);
    vec3 c = mix(zenith, fogColor, horizon);
    c += vec3(0.10, 0.20, 0.38) * rayleigh * (1.0 - horizon) * 0.5;
    c += vec3(1.0, 0.62, 0.32) * mie * 0.035 * (0.4 + horizon);
    return c;
}

// Closed-form exponential height fog integrated along the view ray from y0 (camera) to y1 (fragment).
float heightFogAmount(float d, float y0, float y1) {
    float k = 0.12;
    float dy = y1 - y0;
    float base = fogDensity * exp(-k * y0);
    float integral = abs(dy) < 1e-3 ? base * d : base * (1.0 - exp(-k * dy)) * d / (k * dy);
    return 1.0 - exp(-integral);
}

// Volumetric light shafts: march the view ray and accumulate sunlight that reaches each sample
// (the shadow map decides which samples are lit). Shadows of buildings show up as dark gaps in the haze.
vec3 lightShafts(vec3 ro, vec3 rd, float dist) {
    if (volSteps <= 0 || shadowsOn == 0) return vec3(0.0);
    float maxD = min(dist, 140.0);
    float stepL = maxD / float(volSteps);
    float g = 0.6;
    float cosT = dot(rd, sunDir);
    float phase = 0.0796 * (1.0 - g * g) / pow(1.0 + g * g - 2.0 * g * cosT, 1.5);
    float acc = 0.0;
    for (int i = 0; i < 16; i++) {
        if (i >= volSteps) break;
        float t = (float(i) + 0.5) * stepL;
        acc += shadowTap(ro + rd * t);
    }
    return vec3(1.0, 0.86, 0.62) * acc * stepL * fogDensity * phase * 4.0;
}

void main() {
    vec3 toCam = viewPos - wPos;
    float dist = length(toCam);
    vec3 rd = -toCam / max(dist, 1e-3);
    if (mode == 2) {
        vec3 d = normalize(wPos - viewPos);
        vec3 c = atmosphere(d);
        float s = dot(d, sunDir);
        float disc = smoothstep(0.9989, 0.9992, s);
        c = mix(c, vec3(1.0, 0.92, 0.65), disc);
        float cloud = sin(d.x * 9.0 + sin(d.z * 7.0)) * sin(d.y * 38.0 + d.x * 4.0);
        c = mix(c, vec3(1.0, 0.78, 0.68), smoothstep(0.55, 1.0, cloud) * smoothstep(0.03, 0.12, d.y) * (1.0 - smoothstep(0.2, 0.4, d.y)) * 0.6);
        finalColor = vec4(c, disc > 0.5 ? 1.0 : 0.5);
        return;
    }
    if (mode == 3) {
        // soft contact shadow under a vehicle: a flat, blended disc
        float r = length(lPos.xz);
        finalColor = vec4(0.0, 0.0, 0.0, colDiffuse.a * (1.0 - smoothstep(0.45, 1.0, r)));
        return;
    }
    vec3 base = colDiffuse.rgb;
    vec3 n = normalize(wNormal);
    float spec = 0.0;
    float sss = 0.0;
    if (mode == 4) base *= mix(0.72, 1.0, smoothstep(-2.3, -1.6, tHeight));   // wet sand near the water
    if (mode == 1) {
        // Wave frequencies are multiples of 2pi/1000 so the floating-origin scroll wraps seamlessly.
        float z = wPos.z - scroll;
        float k = 6.2831853 / 1000.0;
        float a = sin(z * k * 90.0 + time * 1.7 + sin(wPos.x * 0.21));
        float b = sin(wPos.x * 0.55 - time * 2.1 + z * k * 40.0);
        n = normalize(vec3(b * 0.10, 1.0, a * 0.13));
        base += vec3(0.04, 0.07, 0.08) * (a * b);
        spec = pow(max(dot(reflect(-sunDir, n), normalize(toCam)), 0.0), 60.0) * 1.3;
        // subsurface scattering: sunlight glows through thin wave crests when looking towards the sun
        sss = pow(max(dot(normalize(toCam), -sunDir), 0.0), 4.0) * 0.35;
        base += vec3(0.02, 0.22, 0.20) * sss;
    }
    float diff = max(dot(n, sunDir), 0.0) * shadowFactor(n);
    vec3 amb = mix(vec3(0.38, 0.34, 0.38), vec3(0.52, 0.58, 0.72), n.y * 0.5 + 0.5);
    vec3 c = base * (amb + vec3(1.0, 0.86, 0.66) * diff * 0.78) + vec3(1.0, 0.75, 0.45) * spec;
    c = mix(c, base * 1.25, emissive);

    // aerial perspective: distance and height haze take the colour of the sky seen along this ray
    float distFog = smoothstep(fogEnd * 0.45, fogEnd, dist);
    float hf = fogDensity > 0.0 ? heightFogAmount(dist, viewPos.y, wPos.y) : 0.0;
    float fog = clamp(distFog + hf * 0.8, 0.0, 1.0);
    c = mix(c, atmosphere(rd), fog);
    c += lightShafts(viewPos, rd, dist) * (1.0 - 0.5 * fog);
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

    // radial: speed blur strength. Streaks radiate from the vanishing point, so the centre stays sharp.
    public const string CompositeFs = @"#version 330
in vec2 fragTexCoord;
uniform sampler2D texture0;
uniform sampler2D bloomTex;
uniform vec2 texel;
uniform float sharpen;
uniform float glow;
uniform float radial;
out vec4 finalColor;
void main() {
    vec2 uv = fragTexCoord;
    vec3 c = texture(texture0, uv).rgb;
    if (radial > 0.0) {
        vec2 v = uv - vec2(0.5, 0.56);
        float w = smoothstep(0.08, 0.6, length(v));
        vec3 acc = c;
        for (int i = 1; i <= 6; i++) {
            float f = float(i) / 6.0;
            acc += texture(texture0, uv - v * radial * f * w).rgb;
        }
        c = acc / 7.0;
    }
    if (sharpen > 0.0) {
        vec3 n = texture(texture0, uv + vec2(texel.x, 0)).rgb + texture(texture0, uv - vec2(texel.x, 0)).rgb
               + texture(texture0, uv + vec2(0, texel.y)).rgb + texture(texture0, uv - vec2(0, texel.y)).rgb;
        c = clamp(c + (c * 4.0 - n) * sharpen, 0.0, 1.0);
    }
    c += texture(bloomTex, uv).rgb * glow;
    vec2 v2 = uv - 0.5;
    c *= 1.0 - dot(v2, v2) * 0.28;
    finalColor = vec4(c, 1.0);
}";
}
