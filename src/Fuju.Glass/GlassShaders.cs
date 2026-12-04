namespace Fuju.Glass;

/// <summary>
/// Cross-backend Contract v1 <see cref="EffectShader"/> programs (WGSL, MSL, and HLSL) backing
/// <see cref="GlassSurfaceNode"/> and <see cref="GlassContainerNode"/>.
/// </summary>
public static class GlassShaders
{
    /// <summary>
    /// Fluent Acrylic fragment shader: balances backdrop luminosity, applies theme tint and saturation vibrancy,
    /// mixes subtle positional monochrome noise grain, and adds directional rim and pointer specular highlights.
    /// </summary>
    public static EffectShader AcrylicShader { get; } = new(
        EffectShader.CurrentContract,
        """
        fn fuju_glass_hash12(coord: vec2<f32>) -> f32 {
            var p3 = fract(vec3<f32>(coord.x, coord.y, coord.x) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return fract((p3.x + p3.y) * p3.z);
        }

        fn fuju_acrylic_sdf(pt: vec2<f32>, b: vec4<f32>, r: vec4<f32>) -> f32 {
            let hs = b.zw * 0.5;
            let d = pt - (b.xy + hs);
            let rx = select(select(r.w, r.x, d.y < 0.0), select(r.z, r.y, d.y < 0.0), d.x >= 0.0);
            let q = abs(d) - hs + vec2<f32>(rx);
            return length(max(q, vec2<f32>(0.0))) + min(max(q.x, q.y), 0.0) - rx;
        }

        fn fuju_effect(input: EffectInput) -> vec4<f32> {
            let s = max(input.scale, 0.0001);
            let tint = fuju_param(0);
            let optics = fuju_param(1);
            let pointer = fuju_param(2);

            let sampled = fuju_input0(input.position);
            let has_bg = sampled.a > 0.0005;
            let safe_a = max(sampled.a, 0.0005);
            var bg = select(tint.rgb, sampled.rgb / safe_a, has_bg);

            let luma = dot(bg, vec3<f32>(0.2126, 0.7152, 0.0722));
            bg = clamp(mix(vec3<f32>(luma), bg, optics.y), vec3<f32>(0.0), vec3<f32>(1.0));
            let balanced = clamp(bg * 0.94 + vec3<f32>(0.03), vec3<f32>(0.0), vec3<f32>(1.0));
            bg = mix(bg, balanced, optics.x);

            var rgb = mix(bg, tint.rgb, clamp(tint.a, 0.0, 1.0));

            let grain = (fuju_glass_hash12(floor(input.position)) - 0.5) * optics.z;
            rgb = clamp(rgb + vec3<f32>(grain), vec3<f32>(0.0), vec3<f32>(1.0));

            let dist = max(-fuju_acrylic_sdf(input.position, input.bounds, input.corner_radii) / s, 0.0);
            let dir = normalize((input.position - (input.bounds.xy + input.bounds.zw * 0.5)) + vec2<f32>(0.0001));
            let key_light = dot(dir, vec2<f32>(-0.6, -0.8)) * 0.5 + 0.5;
            let rim = exp(-dist * 0.9) * (0.28 + 0.72 * key_light) * optics.w;
            rgb = clamp(rgb + vec3<f32>(rim * 0.24), vec3<f32>(0.0), vec3<f32>(1.0));

            if (pointer.w > 0.5 && pointer.z > 0.001) {
                let local_p = (input.position - input.bounds.xy) / s;
                let d_ptr = length(local_p - pointer.xy);
                let radius = max(min(input.bounds.z, input.bounds.w) / s * 0.65, 36.0);
                let glow = exp(-(d_ptr * d_ptr) / (radius * radius)) * pointer.z;
                rgb = clamp(rgb + vec3<f32>(glow * 0.22), vec3<f32>(0.0), vec3<f32>(1.0));
            }

            let out_a = clamp(max(sampled.a, clamp(tint.a, 0.0, 1.0)), 0.0, 1.0);
            return vec4<f32>(rgb * out_a, out_a);
        }
        """u8,
        """
        inline float _fuju_glass_hash12(float2 coord) {
            float3 p3 = fract(float3(coord.x, coord.y, coord.x) * 0.1031f);
            p3 += dot(p3, p3.yzx + 33.33f);
            return fract((p3.x + p3.y) * p3.z);
        }

        inline float _fuju_acrylic_sdf(float2 pt, float4 b, float4 r) {
            float2 hs = b.zw * 0.5f;
            float2 d = pt - (b.xy + hs);
            float rx = d.x < 0.0f ? (d.y < 0.0f ? r.x : r.w) : (d.y < 0.0f ? r.y : r.z);
            float2 q = abs(d) - hs + float2(rx);
            return length(max(q, float2(0.0f))) + min(max(q.x, q.y), 0.0f) - rx;
        }

        float4 fuju_effect(EffectInput input) {
            float s = max(input.scale, 0.0001f);
            float4 tint = fuju_param(0);
            float4 optics = fuju_param(1);
            float4 pointer = fuju_param(2);

            float4 sampled = fuju_input0(input.position);
            bool has_bg = sampled.a > 0.0005f;
            float safe_a = max(sampled.a, 0.0005f);
            float3 bg = has_bg ? (sampled.rgb / safe_a) : tint.rgb;

            float luma = dot(bg, float3(0.2126f, 0.7152f, 0.0722f));
            bg = clamp(mix(float3(luma), bg, optics.y), float3(0.0f), float3(1.0f));
            float3 balanced = clamp(bg * 0.94f + float3(0.03f), float3(0.0f), float3(1.0f));
            bg = mix(bg, balanced, optics.x);

            float3 rgb = mix(bg, tint.rgb, clamp(tint.a, 0.0f, 1.0f));

            float grain = (_fuju_glass_hash12(floor(input.position)) - 0.5f) * optics.z;
            rgb = clamp(rgb + float3(grain), float3(0.0f), float3(1.0f));

            float dist = max(-_fuju_acrylic_sdf(input.position, input.bounds, input.corner_radii) / s, 0.0f);
            float2 dir = normalize((input.position - (input.bounds.xy + input.bounds.zw * 0.5f)) + float2(0.0001f));
            float key_light = dot(dir, float2(-0.6f, -0.8f)) * 0.5f + 0.5f;
            float rim = exp(-dist * 0.9f) * (0.28f + 0.72f * key_light) * optics.w;
            rgb = clamp(rgb + float3(rim * 0.24f), float3(0.0f), float3(1.0f));

            if (pointer.w > 0.5f && pointer.z > 0.001f) {
                float2 local_p = (input.position - input.bounds.xy) / s;
                float d_ptr = length(local_p - pointer.xy);
                float radius = max(min(input.bounds.z, input.bounds.w) / s * 0.65f, 36.0f);
                float glow = exp(-(d_ptr * d_ptr) / (radius * radius)) * pointer.z;
                rgb = clamp(rgb + float3(glow * 0.22f), float3(0.0f), float3(1.0f));
            }

            float out_a = clamp(max(sampled.a, clamp(tint.a, 0.0f, 1.0f)), 0.0f, 1.0f);
            return float4(rgb * out_a, out_a);
        }
        """u8,
        """
        float _fuju_glass_hash12(float2 coord)
        {
            float3 p3 = frac(float3(coord.x, coord.y, coord.x) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return frac((p3.x + p3.y) * p3.z);
        }

        float _fuju_acrylic_sdf(float2 pt, float4 b, float4 r)
        {
            float2 hs = b.zw * 0.5;
            float2 d = pt - (b.xy + hs);
            float rx = d.x < 0.0 ? (d.y < 0.0 ? r.x : r.w) : (d.y < 0.0 ? r.y : r.z);
            float2 q = abs(d) - hs + float2(rx, rx);
            return length(max(q, float2(0.0, 0.0))) + min(max(q.x, q.y), 0.0) - rx;
        }

        float4 fuju_effect(EffectInput input)
        {
            float s = max(input.scale, 0.0001);
            float4 tint = fuju_param(0);
            float4 optics = fuju_param(1);
            float4 pointer = fuju_param(2);

            float4 sampled = fuju_input0(input.position);
            bool has_bg = sampled.a > 0.0005;
            float safe_a = max(sampled.a, 0.0005);
            float3 bg = has_bg ? (sampled.rgb / safe_a) : tint.rgb;

            float luma = dot(bg, float3(0.2126, 0.7152, 0.0722));
            bg = clamp(lerp(float3(luma, luma, luma), bg, optics.y), float3(0.0, 0.0, 0.0), float3(1.0, 1.0, 1.0));
            float3 balanced = clamp(bg * 0.94 + float3(0.03, 0.03, 0.03), float3(0.0, 0.0, 0.0), float3(1.0, 1.0, 1.0));
            bg = lerp(bg, balanced, optics.x);

            float3 rgb = lerp(bg, tint.rgb, clamp(tint.a, 0.0, 1.0));

            float grain = (_fuju_glass_hash12(floor(input.position)) - 0.5) * optics.z;
            rgb = clamp(rgb + float3(grain, grain, grain), float3(0.0, 0.0, 0.0), float3(1.0, 1.0, 1.0));

            float dist = max(-_fuju_acrylic_sdf(input.position, input.bounds, input.corner_radii) / s, 0.0);
            float2 dir = normalize((input.position - (input.bounds.xy + input.bounds.zw * 0.5)) + float2(0.0001, 0.0001));
            float key_light = dot(dir, float2(-0.6, -0.8)) * 0.5 + 0.5;
            float rim = exp(-dist * 0.9) * (0.28 + 0.72 * key_light) * optics.w;
            rgb = clamp(rgb + float3(rim * 0.24, rim * 0.24, rim * 0.24), float3(0.0, 0.0, 0.0), float3(1.0, 1.0, 1.0));

            if (pointer.w > 0.5 && pointer.z > 0.001)
            {
                float2 local_p = (input.position - input.bounds.xy) / s;
                float d_ptr = length(local_p - pointer.xy);
                float radius = max(min(input.bounds.z, input.bounds.w) / s * 0.65, 36.0);
                float glow = exp(-(d_ptr * d_ptr) / (radius * radius)) * pointer.z;
                rgb = clamp(rgb + float3(glow * 0.22, glow * 0.22, glow * 0.22), float3(0.0, 0.0, 0.0), float3(1.0, 1.0, 1.0));
            }

            float out_a = clamp(max(sampled.a, clamp(tint.a, 0.0, 1.0)), 0.0, 1.0);
            return float4(rgb * out_a, out_a);
        }
        """u8);

    /// <summary>
    /// Optical Liquid Glass fragment shader supporting 1 to 8 smooth-min merged rounded rectangles,
    /// monotone bezel refraction, gentle whole-surface lens depth, 5-tap spectral dispersion, cohesive
    /// full-surface light/dark tonal glass compression, fine directional rim lighting, and hairline framing.
    /// </summary>
    public static EffectShader LiquidShader { get; } = new(
        EffectShader.CurrentContract,
        """
        fn fuju_liquid_rbox(p: vec2<f32>, c: vec2<f32>, hs: vec2<f32>, r: vec4<f32>) -> f32 {
            let d = p - c;
            let rad = select(select(r.w, r.x, d.y < 0.0), select(r.z, r.y, d.y < 0.0), d.x >= 0.0);
            let q = abs(d) - hs + vec2<f32>(rad);
            return length(max(q, vec2<f32>(0.0))) + min(max(q.x, q.y), 0.0) - rad;
        }

        fn fuju_liquid_smin(a: f32, b: f32, k: f32) -> f32 {
            if (k <= 0.01) {
                return min(a, b);
            }
            let h = max(k - abs(a - b), 0.0) / k;
            return min(a, b) - h * h * k * 0.25;
        }

        fn fuju_liquid_sdf(local_p: vec2<f32>, count: u32, merge_k: f32) -> f32 {
            var d = 1e6;
            for (var i = 0u; i < 8u; i = i + 1u) {
                if (i >= count) {
                    break;
                }
                let geom = fuju_param(4u + i * 2u);
                let radii = fuju_param(5u + i * 2u);
                let di = fuju_liquid_rbox(local_p, geom.xy, geom.zw, radii);
                if (i == 0u) {
                    d = di;
                } else {
                    d = fuju_liquid_smin(d, di, merge_k);
                }
            }
            return d;
        }

        fn fuju_sample_bg(pos: vec2<f32>, fallback_rgb: vec3<f32>) -> vec4<f32> {
            let samp = fuju_input0(pos);
            let sa = max(samp.a, 0.0005);
            let rgb = select(fallback_rgb, samp.rgb / sa, samp.a > 0.0005);
            return vec4<f32>(rgb, samp.a);
        }

        fn fuju_effect(input: EffectInput) -> vec4<f32> {
            let s = max(input.scale, 0.0001);
            let p0 = fuju_param(0);
            let tint = fuju_param(1);
            let p2 = fuju_param(2);
            let ptr = fuju_param(3);

            let count = min(u32(max(p0.x, 1.0)), 8u);
            let merge_k = max(p0.y, 0.0);
            let refract_strength = p0.z;
            let bezel = max(p0.w, 1.0);
            let dispersion = p2.x;
            let chroma_scale = p2.y;
            let specular = p2.z;
            let is_clear = p2.w < -0.5;
            let veil_t = clamp(p2.w, 0.0, 1.0);
            let is_dark = select(0.0, 1.0, ptr.w >= 1.5);
            let tint_amt = clamp(ptr.w - is_dark * 2.0, 0.0, 1.0);

            let local_p = (input.position - input.bounds.xy) / s;

            let d = fuju_liquid_sdf(local_p, count, merge_k);

            let mask = clamp(0.5 - d * s, 0.0, 1.0);
            var sh_a = 0.0;
            if (!is_clear && veil_t > 0.01 && mask < 0.999) {
                let d_sh = fuju_liquid_sdf(local_p - vec2<f32>(0.0, 4.0), count, merge_k);
                let ds = max(d_sh, 0.0);
                let sh_win = clamp(1.0 - ds / 24.0, 0.0, 1.0);
                let amb_a = mix(0.075, 0.115, is_dark) * exp(-ds / 12.0) * (sh_win * sh_win);
                let contact_a = (1.0 - is_dark) * 0.16 * exp(-max(d, 0.0) / 0.55);
                sh_a = clamp(amb_a + contact_a, 0.0, 0.35) * veil_t;
            }
            if (mask <= 0.001) {
                return vec4<f32>(0.0, 0.0, 0.0, sh_a);
            }

            let eps = 0.75;
            let gx = fuju_liquid_sdf(local_p + vec2<f32>(eps, 0.0), count, merge_k) - fuju_liquid_sdf(local_p - vec2<f32>(eps, 0.0), count, merge_k);
            let gy = fuju_liquid_sdf(local_p + vec2<f32>(0.0, eps), count, merge_k) - fuju_liquid_sdf(local_p - vec2<f32>(0.0, eps), count, merge_k);
            let grad = vec2<f32>(gx, gy);
            let grad_len = length(grad);
            let normal = select(vec2<f32>(0.0, 0.0), grad / max(grad_len, 0.0001), grad_len > 0.0001);

            let depth = max(-d, 0.0);
            let rim_t = clamp(1.0 - depth / bezel, 0.0, 1.0);
            let qc = 1.0 - sqrt(max(0.0, 1.0 - rim_t * rim_t));
            let prof = qc * (0.45 + 0.55 * rim_t * rim_t);
            let offset_px = -normal * (refract_strength * prof) * s;

            let disp = dispersion * rim_t;
            var rgb = vec3<f32>(0.0, 0.0, 0.0);
            var samp_a = 0.0;
            if (disp > 0.01 && dot(offset_px, offset_px) > 0.01) {
                let inv_w = vec3<f32>(0.57142857, 0.4, 0.57142857);
                var acc = vec3<f32>(0.0, 0.0, 0.0);
                var acc_a = 0.0;
                for (var i = 0u; i < 5u; i = i + 1u) {
                    let st = f32(i) * 0.5 - 1.0;
                    let k = 1.0 + disp * 0.45 * st;
                    let w = max(vec3<f32>(0.0, 0.0, 0.0), vec3<f32>(1.0, 1.0, 1.0) - abs(vec3<f32>(st, st, st) - vec3<f32>(1.0, 0.0, -1.0)) / 1.2);
                    let samp = fuju_sample_bg(input.position + offset_px * k, tint.rgb);
                    acc = acc + samp.rgb * w;
                    acc_a = acc_a + samp.a * w.y;
                }
                rgb = clamp(acc * inv_w, vec3<f32>(0.0, 0.0, 0.0), vec3<f32>(1.0, 1.0, 1.0));
                samp_a = clamp(acc_a * inv_w.y, 0.0, 1.0);
            } else {
                let samp_g = fuju_sample_bg(input.position + offset_px, tint.rgb);
                rgb = samp_g.rgb;
                samp_a = samp_g.a;
            }

            let luma = dot(rgb, vec3<f32>(0.2126, 0.7152, 0.0722));
            let chroma = rgb - vec3<f32>(luma, luma, luma);
            var new_luma = 0.0;
            if (is_clear) {
                new_luma = clamp(0.953 * luma + 0.127, 0.0, 1.0);
            } else {
                let lo_l = clamp(tint_amt * 2.0, 0.0, 1.0);
                let hi_l = clamp((tint_amt - 0.5) * 2.0, 0.0, 1.0);
                let light_a = mix(0.6555, 0.5059, lo_l) + (0.3076 - 0.5059) * hi_l;
                let light_b = mix(0.4080, 0.5433, lo_l) + (0.7271 - 0.5433) * hi_l;
                let light_target = clamp(light_a * luma + light_b, 0.0, 1.0);

                let lo_d = clamp((0.5 - tint_amt) * 2.0, 0.0, 1.0);
                let hi_d = clamp((tint_amt - 0.5) * 2.0, 0.0, 1.0);
                let dark_base = 0.0460 + 1.5696 * luma / (1.0 + 1.8815 * luma) + 0.0497 * luma * lo_d;
                let dark_alpha = clamp(hi_d * (0.7483 - 0.3145 * hi_d), 0.0, 0.95);
                let dark_target = clamp(mix(dark_base, 0.1114, dark_alpha), 0.0, 1.0);

                let target_luma = mix(light_target, dark_target, is_dark);
                new_luma = mix(luma, target_luma, veil_t);
            }
            rgb = clamp(vec3<f32>(new_luma, new_luma, new_luma) + chroma * chroma_scale, vec3<f32>(0.0, 0.0, 0.0), vec3<f32>(1.0, 1.0, 1.0));
            if (tint.a > 0.001) {
                rgb = mix(rgb, tint.rgb, clamp(tint.a, 0.0, 1.0));
            }

            let ny2 = normal.y * normal.y;
            let nx2 = normal.x * normal.x;
            let sharp_rim = exp(-depth / 0.85);
            let bevel_sheen = exp(-depth / 4.8);
            var rim_light = 0.0;
            var side_dark = 0.0;
            if (is_clear) {
                rim_light = (0.50 * ny2 * sharp_rim + 0.11 * ny2 * bevel_sheen) * specular;
                side_dark = 0.32 * nx2 * exp(-depth / 0.55);
            } else {
                rim_light = (0.26 * ny2 * sharp_rim + 0.035 * ny2 * bevel_sheen) * specular;
                side_dark = mix(0.26, 0.20, is_dark) * nx2 * exp(-depth / 0.55);
            }
            var ptr_glow = 0.0;
            if (ptr.z > 0.001) {
                let d_ptr = length(local_p - ptr.xy);
                let ptr_radius = max(min(input.bounds.z, input.bounds.w) / s * 0.55, 32.0);
                ptr_glow = exp(-(d_ptr * d_ptr) / (ptr_radius * ptr_radius)) * ptr.z * 0.14;
            }
            let rim_add = rim_light + ptr_glow;
            rgb = clamp(rgb + vec3<f32>(rim_add, rim_add, rim_add) - vec3<f32>(side_dark, side_dark, side_dark), vec3<f32>(0.0, 0.0, 0.0), vec3<f32>(1.0, 1.0, 1.0));

            let min_a = select(veil_t * 0.25, 0.12, is_clear);
            let glass_a = clamp(max(samp_a, max(tint.a, min_a)) + rim_light * 0.25, 0.0, 1.0) * mask;
            let out_a = clamp(glass_a + sh_a * (1.0 - glass_a), 0.0, 1.0);
            return vec4<f32>(rgb * glass_a, out_a);
        }
        """u8,
        """
        inline float _fuju_liquid_rbox(float2 p, float2 c, float2 hs, float4 r) {
            float2 d = p - c;
            float rad = d.x < 0.0f ? (d.y < 0.0f ? r.x : r.w) : (d.y < 0.0f ? r.y : r.z);
            float2 q = abs(d) - hs + float2(rad);
            return length(max(q, float2(0.0f))) + min(max(q.x, q.y), 0.0f) - rad;
        }

        inline float _fuju_liquid_smin(float a, float b, float k) {
            if (k <= 0.01f) {
                return min(a, b);
            }
            float h = max(k - abs(a - b), 0.0f) / k;
            return min(a, b) - h * h * k * 0.25f;
        }

        inline float _fuju_liquid_sdf(float2 local_p, uint count, float merge_k, FUJU_EFFECT_PARAMS) {
            float d = 1e6f;
            for (uint i = 0u; i < 8u; i++) {
                if (i >= count) {
                    break;
                }
                float4 geom = fuju_param(4u + i * 2u);
                float4 radii = fuju_param(5u + i * 2u);
                float di = _fuju_liquid_rbox(local_p, geom.xy, geom.zw, radii);
                d = (i == 0u) ? di : _fuju_liquid_smin(d, di, merge_k);
            }
            return d;
        }

        inline float4 _fuju_sample_bg(float2 pos, float3 fallback_rgb, FUJU_EFFECT_PARAMS) {
            float4 samp = fuju_input0(pos);
            float sa = max(samp.a, 0.0005f);
            float3 rgb = samp.a > 0.0005f ? (samp.rgb / sa) : fallback_rgb;
            return float4(rgb, samp.a);
        }

        float4 fuju_effect(EffectInput input) {
            float s = max(input.scale, 0.0001f);
            float4 p0 = fuju_param(0);
            float4 tint = fuju_param(1);
            float4 p2 = fuju_param(2);
            float4 ptr = fuju_param(3);

            uint count = min(uint(max(p0.x, 1.0f)), 8u);
            float merge_k = max(p0.y, 0.0f);
            float refract_strength = p0.z;
            float bezel = max(p0.w, 1.0f);
            float dispersion = p2.x;
            float chroma_scale = p2.y;
            float specular = p2.z;
            bool is_clear = p2.w < -0.5f;
            float veil_t = clamp(p2.w, 0.0f, 1.0f);
            float is_dark = ptr.w >= 1.5f ? 1.0f : 0.0f;
            float tint_amt = clamp(ptr.w - is_dark * 2.0f, 0.0f, 1.0f);

            float2 local_p = (input.position - input.bounds.xy) / s;

            float d = _fuju_liquid_sdf(local_p, count, merge_k, FUJU_EFFECT_ARGS);

            float mask = clamp(0.5f - d * s, 0.0f, 1.0f);
            float sh_a = 0.0f;
            if (!is_clear && veil_t > 0.01f && mask < 0.999f) {
                float d_sh = _fuju_liquid_sdf(local_p - float2(0.0f, 4.0f), count, merge_k, FUJU_EFFECT_ARGS);
                float ds = max(d_sh, 0.0f);
                float sh_win = clamp(1.0f - ds / 24.0f, 0.0f, 1.0f);
                float amb_a = mix(0.075f, 0.115f, is_dark) * exp(-ds / 12.0f) * (sh_win * sh_win);
                float contact_a = (1.0f - is_dark) * 0.16f * exp(-max(d, 0.0f) / 0.55f);
                sh_a = clamp(amb_a + contact_a, 0.0f, 0.35f) * veil_t;
            }
            if (mask <= 0.001f) {
                return float4(0.0f, 0.0f, 0.0f, sh_a);
            }

            float eps = 0.75f;
            float gx = _fuju_liquid_sdf(local_p + float2(eps, 0.0f), count, merge_k, FUJU_EFFECT_ARGS) - _fuju_liquid_sdf(local_p - float2(eps, 0.0f), count, merge_k, FUJU_EFFECT_ARGS);
            float gy = _fuju_liquid_sdf(local_p + float2(0.0f, eps), count, merge_k, FUJU_EFFECT_ARGS) - _fuju_liquid_sdf(local_p - float2(0.0f, eps), count, merge_k, FUJU_EFFECT_ARGS);
            float2 grad = float2(gx, gy);
            float grad_len = length(grad);
            float2 normal = grad_len > 0.0001f ? (grad / grad_len) : float2(0.0f, 0.0f);

            float depth = max(-d, 0.0f);
            float rim_t = clamp(1.0f - depth / bezel, 0.0f, 1.0f);
            float qc = 1.0f - sqrt(max(0.0f, 1.0f - rim_t * rim_t));
            float prof = qc * (0.45f + 0.55f * rim_t * rim_t);
            float2 offset_px = -normal * (refract_strength * prof) * s;

            float disp = dispersion * rim_t;
            float3 rgb = float3(0.0f, 0.0f, 0.0f);
            float samp_a = 0.0f;
            if (disp > 0.01f && dot(offset_px, offset_px) > 0.01f) {
                float3 inv_w = float3(0.57142857f, 0.4f, 0.57142857f);
                float3 acc = float3(0.0f, 0.0f, 0.0f);
                float acc_a = 0.0f;
                for (uint i = 0u; i < 5u; i++) {
                    float st = float(i) * 0.5f - 1.0f;
                    float k = 1.0f + disp * 0.45f * st;
                    float3 w = max(float3(0.0f, 0.0f, 0.0f), float3(1.0f, 1.0f, 1.0f) - abs(float3(st, st, st) - float3(1.0f, 0.0f, -1.0f)) / 1.2f);
                    float4 samp = _fuju_sample_bg(input.position + offset_px * k, tint.rgb, FUJU_EFFECT_ARGS);
                    acc = acc + samp.rgb * w;
                    acc_a = acc_a + samp.a * w.y;
                }
                rgb = clamp(acc * inv_w, float3(0.0f, 0.0f, 0.0f), float3(1.0f, 1.0f, 1.0f));
                samp_a = clamp(acc_a * inv_w.y, 0.0f, 1.0f);
            } else {
                float4 samp_g = _fuju_sample_bg(input.position + offset_px, tint.rgb, FUJU_EFFECT_ARGS);
                rgb = samp_g.rgb;
                samp_a = samp_g.a;
            }

            float luma = dot(rgb, float3(0.2126f, 0.7152f, 0.0722f));
            float3 chroma = rgb - float3(luma, luma, luma);
            float new_luma = 0.0f;
            if (is_clear) {
                new_luma = clamp(0.953f * luma + 0.127f, 0.0f, 1.0f);
            } else {
                float lo_l = clamp(tint_amt * 2.0f, 0.0f, 1.0f);
                float hi_l = clamp((tint_amt - 0.5f) * 2.0f, 0.0f, 1.0f);
                float light_a = mix(0.6555f, 0.5059f, lo_l) + (0.3076f - 0.5059f) * hi_l;
                float light_b = mix(0.4080f, 0.5433f, lo_l) + (0.7271f - 0.5433f) * hi_l;
                float light_target = clamp(light_a * luma + light_b, 0.0f, 1.0f);

                float lo_d = clamp((0.5f - tint_amt) * 2.0f, 0.0f, 1.0f);
                float hi_d = clamp((tint_amt - 0.5f) * 2.0f, 0.0f, 1.0f);
                float dark_base = 0.0460f + 1.5696f * luma / (1.0f + 1.8815f * luma) + 0.0497f * luma * lo_d;
                float dark_alpha = clamp(hi_d * (0.7483f - 0.3145f * hi_d), 0.0f, 0.95f);
                float dark_target = clamp(mix(dark_base, 0.1114f, dark_alpha), 0.0f, 1.0f);

                float target_luma = mix(light_target, dark_target, is_dark);
                new_luma = mix(luma, target_luma, veil_t);
            }
            rgb = clamp(float3(new_luma, new_luma, new_luma) + chroma * chroma_scale, float3(0.0f, 0.0f, 0.0f), float3(1.0f, 1.0f, 1.0f));
            if (tint.a > 0.001f) {
                rgb = mix(rgb, tint.rgb, clamp(tint.a, 0.0f, 1.0f));
            }

            float ny2 = normal.y * normal.y;
            float nx2 = normal.x * normal.x;
            float sharp_rim = exp(-depth / 0.85f);
            float bevel_sheen = exp(-depth / 4.8f);
            float rim_light = 0.0f;
            float side_dark = 0.0f;
            if (is_clear) {
                rim_light = (0.50f * ny2 * sharp_rim + 0.11f * ny2 * bevel_sheen) * specular;
                side_dark = 0.32f * nx2 * exp(-depth / 0.55f);
            } else {
                rim_light = (0.26f * ny2 * sharp_rim + 0.035f * ny2 * bevel_sheen) * specular;
                side_dark = mix(0.26f, 0.20f, is_dark) * nx2 * exp(-depth / 0.55f);
            }
            float ptr_glow = 0.0f;
            if (ptr.z > 0.001f) {
                float d_ptr = length(local_p - ptr.xy);
                float ptr_radius = max(min(input.bounds.z, input.bounds.w) / s * 0.55f, 32.0f);
                ptr_glow = exp(-(d_ptr * d_ptr) / (ptr_radius * ptr_radius)) * ptr.z * 0.14f;
            }
            float rim_add = rim_light + ptr_glow;
            rgb = clamp(rgb + float3(rim_add, rim_add, rim_add) - float3(side_dark, side_dark, side_dark), float3(0.0f, 0.0f, 0.0f), float3(1.0f, 1.0f, 1.0f));

            float min_a = is_clear ? 0.12f : (veil_t * 0.25f);
            float glass_a = clamp(max(samp_a, max(tint.a, min_a)) + rim_light * 0.25f, 0.0f, 1.0f) * mask;
            float out_a = clamp(glass_a + sh_a * (1.0f - glass_a), 0.0f, 1.0f);
            return float4(rgb * glass_a, out_a);
        }
        """u8,
        """
        float _fuju_liquid_rbox(float2 p, float2 c, float2 hs, float4 r)
        {
            float2 d = p - c;
            float rad = d.x < 0.0 ? (d.y < 0.0 ? r.x : r.w) : (d.y < 0.0 ? r.y : r.z);
            float2 q = abs(d) - hs + float2(rad, rad);
            return length(max(q, float2(0.0, 0.0))) + min(max(q.x, q.y), 0.0) - rad;
        }

        float _fuju_liquid_smin(float a, float b, float k)
        {
            if (k <= 0.01)
                return min(a, b);
            float h = max(k - abs(a - b), 0.0) / k;
            return min(a, b) - h * h * k * 0.25;
        }

        float _fuju_liquid_sdf(float2 local_p, uint count, float merge_k)
        {
            float d = 1e6;
            [loop]
            for (uint i = 0u; i < 8u; i++)
            {
                if (i >= count)
                    break;
                float4 geom = fuju_param(4u + i * 2u);
                float4 radii = fuju_param(5u + i * 2u);
                float di = _fuju_liquid_rbox(local_p, geom.xy, geom.zw, radii);
                d = (i == 0u) ? di : _fuju_liquid_smin(d, di, merge_k);
            }
            return d;
        }

        float4 _fuju_sample_bg(float2 pos, float3 fallback_rgb)
        {
            float4 samp = fuju_input0(pos);
            float sa = max(samp.a, 0.0005);
            float3 rgb = samp.a > 0.0005 ? (samp.rgb / sa) : fallback_rgb;
            return float4(rgb, samp.a);
        }

        float4 fuju_effect(EffectInput input)
        {
            float s = max(input.scale, 0.0001);
            float4 p0 = fuju_param(0);
            float4 tint = fuju_param(1);
            float4 p2 = fuju_param(2);
            float4 ptr = fuju_param(3);

            uint count = min((uint)max(p0.x, 1.0), 8u);
            float merge_k = max(p0.y, 0.0);
            float refract_strength = p0.z;
            float bezel = max(p0.w, 1.0);
            float dispersion = p2.x;
            float chroma_scale = p2.y;
            float specular = p2.z;
            bool is_clear = p2.w < -0.5;
            float veil_t = clamp(p2.w, 0.0, 1.0);
            float is_dark = ptr.w >= 1.5 ? 1.0 : 0.0;
            float tint_amt = clamp(ptr.w - is_dark * 2.0, 0.0, 1.0);

            float2 local_p = (input.position - input.bounds.xy) / s;

            float d = _fuju_liquid_sdf(local_p, count, merge_k);

            float mask = clamp(0.5 - d * s, 0.0, 1.0);
            float sh_a = 0.0;
            if (!is_clear && veil_t > 0.01 && mask < 0.999)
            {
                float d_sh = _fuju_liquid_sdf(local_p - float2(0.0, 4.0), count, merge_k);
                float ds = max(d_sh, 0.0);
                float sh_win = clamp(1.0 - ds / 24.0, 0.0, 1.0);
                float amb_a = lerp(0.075, 0.115, is_dark) * exp(-ds / 12.0) * (sh_win * sh_win);
                float contact_a = (1.0 - is_dark) * 0.16 * exp(-max(d, 0.0) / 0.55);
                sh_a = clamp(amb_a + contact_a, 0.0, 0.35) * veil_t;
            }
            if (mask <= 0.001)
                return float4(0.0, 0.0, 0.0, sh_a);

            float eps = 0.75;
            float gx = _fuju_liquid_sdf(local_p + float2(eps, 0.0), count, merge_k) - _fuju_liquid_sdf(local_p - float2(eps, 0.0), count, merge_k);
            float gy = _fuju_liquid_sdf(local_p + float2(0.0, eps), count, merge_k) - _fuju_liquid_sdf(local_p - float2(0.0, eps), count, merge_k);
            float2 grad = float2(gx, gy);
            float grad_len = length(grad);
            float2 normal = grad_len > 0.0001 ? (grad / grad_len) : float2(0.0, 0.0);

            float depth = max(-d, 0.0);
            float rim_t = clamp(1.0 - depth / bezel, 0.0, 1.0);
            float qc = 1.0 - sqrt(max(0.0, 1.0 - rim_t * rim_t));
            float prof = qc * (0.45 + 0.55 * rim_t * rim_t);
            float2 offset_px = -normal * (refract_strength * prof) * s;

            float disp = dispersion * rim_t;
            float3 rgb = float3(0.0, 0.0, 0.0);
            float samp_a = 0.0;
            if (disp > 0.01 && dot(offset_px, offset_px) > 0.01)
            {
                float3 inv_w = float3(0.57142857, 0.4, 0.57142857);
                float3 acc = float3(0.0, 0.0, 0.0);
                float acc_a = 0.0;
                [unroll]
                for (uint i = 0u; i < 5u; i++)
                {
                    float st = (float)i * 0.5 - 1.0;
                    float k = 1.0 + disp * 0.45 * st;
                    float3 w = max(float3(0.0, 0.0, 0.0), float3(1.0, 1.0, 1.0) - abs(float3(st, st, st) - float3(1.0, 0.0, -1.0)) / 1.2);
                    float4 samp = _fuju_sample_bg(input.position + offset_px * k, tint.rgb);
                    acc = acc + samp.rgb * w;
                    acc_a = acc_a + samp.a * w.y;
                }
                rgb = clamp(acc * inv_w, float3(0.0, 0.0, 0.0), float3(1.0, 1.0, 1.0));
                samp_a = clamp(acc_a * inv_w.y, 0.0, 1.0);
            }
            else
            {
                float4 samp_g = _fuju_sample_bg(input.position + offset_px, tint.rgb);
                rgb = samp_g.rgb;
                samp_a = samp_g.a;
            }

            float luma = dot(rgb, float3(0.2126, 0.7152, 0.0722));
            float3 chroma = rgb - float3(luma, luma, luma);
            float new_luma = 0.0;
            if (is_clear)
            {
                new_luma = clamp(0.953 * luma + 0.127, 0.0, 1.0);
            }
            else
            {
                float lo_l = clamp(tint_amt * 2.0, 0.0, 1.0);
                float hi_l = clamp((tint_amt - 0.5) * 2.0, 0.0, 1.0);
                float light_a = lerp(0.6555, 0.5059, lo_l) + (0.3076 - 0.5059) * hi_l;
                float light_b = lerp(0.4080, 0.5433, lo_l) + (0.7271 - 0.5433) * hi_l;
                float light_target = clamp(light_a * luma + light_b, 0.0, 1.0);

                float lo_d = clamp((0.5 - tint_amt) * 2.0, 0.0, 1.0);
                float hi_d = clamp((tint_amt - 0.5) * 2.0, 0.0, 1.0);
                float dark_base = 0.0460 + 1.5696 * luma / (1.0 + 1.8815 * luma) + 0.0497 * luma * lo_d;
                float dark_alpha = clamp(hi_d * (0.7483 - 0.3145 * hi_d), 0.0, 0.95);
                float dark_target = clamp(lerp(dark_base, 0.1114, dark_alpha), 0.0, 1.0);

                float target_luma = lerp(light_target, dark_target, is_dark);
                new_luma = lerp(luma, target_luma, veil_t);
            }
            rgb = clamp(float3(new_luma, new_luma, new_luma) + chroma * chroma_scale, float3(0.0, 0.0, 0.0), float3(1.0, 1.0, 1.0));
            if (tint.a > 0.001)
                rgb = lerp(rgb, tint.rgb, clamp(tint.a, 0.0, 1.0));

            float ny2 = normal.y * normal.y;
            float nx2 = normal.x * normal.x;
            float sharp_rim = exp(-depth / 0.85);
            float bevel_sheen = exp(-depth / 4.8);
            float rim_light = 0.0;
            float side_dark = 0.0;
            if (is_clear)
            {
                rim_light = (0.50 * ny2 * sharp_rim + 0.11 * ny2 * bevel_sheen) * specular;
                side_dark = 0.32 * nx2 * exp(-depth / 0.55);
            }
            else
            {
                rim_light = (0.26 * ny2 * sharp_rim + 0.035 * ny2 * bevel_sheen) * specular;
                side_dark = lerp(0.26, 0.20, is_dark) * nx2 * exp(-depth / 0.55);
            }
            float ptr_glow = 0.0;
            if (ptr.z > 0.001)
            {
                float d_ptr = length(local_p - ptr.xy);
                float ptr_radius = max(min(input.bounds.z, input.bounds.w) / s * 0.55, 32.0);
                ptr_glow = exp(-(d_ptr * d_ptr) / (ptr_radius * ptr_radius)) * ptr.z * 0.14;
            }
            float rim_add = rim_light + ptr_glow;
            rgb = clamp(rgb + float3(rim_add, rim_add, rim_add) - float3(side_dark, side_dark, side_dark), float3(0.0, 0.0, 0.0), float3(1.0, 1.0, 1.0));

            float min_a = is_clear ? 0.12 : (veil_t * 0.25);
            float glass_a = clamp(max(samp_a, max(tint.a, min_a)) + rim_light * 0.25, 0.0, 1.0) * mask;
            float out_a = clamp(glass_a + sh_a * (1.0 - glass_a), 0.0, 1.0);
            return float4(rgb * glass_a, out_a);
        }
        """u8);

    /// <summary>
    /// Single-pass iOS 26/27 Liquid Glass lens shader (<c>input0</c> = backdrop including track and glyphs, <c>input1</c> = none).
    /// Applies center-preserving vertical track zoom-out, curvature-weighted anisotropic inward convex magnification,
    /// 5-tap spectral dispersion, arched capsule silhouette, soft drop shadow, and directional rim/hairline lighting.
    /// </summary>
    internal static EffectShader LiquidLensShader { get; } = new(
        EffectShader.CurrentContract,
        """
        fn fuju_arched_capsule_sdf(p: vec2<f32>, c: vec2<f32>, hs: vec2<f32>, arch: f32) -> f32 {
            let dx = p.x - c.x;
            let dy = p.y - c.y;
            let u = clamp(dx / max(hs.x, 1.0), -1.0, 1.0);
            let om = max(1.0 - u * u, 0.0);
            let sy = 1.0 + arch * om * sqrt(om);
            let r = min(hs.x, hs.y);
            let q = abs(vec2<f32>(dx, dy / sy)) - hs + vec2<f32>(r, r);
            return (length(max(q, vec2<f32>(0.0, 0.0))) + min(max(q.x, q.y), 0.0) - r) * sy;
        }

        fn fuju_sample_backdrop_rgb(phys_pos: vec2<f32>, fallback_rgb: vec3<f32>) -> vec3<f32> {
            let s0 = fuju_input0(phys_pos);
            return select(fallback_rgb, s0.rgb / max(s0.a, 0.0005), s0.a > 0.0005);
        }

        fn fuju_effect(input: EffectInput) -> vec4<f32> {
            let s = max(input.scale, 0.0001);
            let p0 = fuju_param(0u);
            let p1 = fuju_param(1u);
            let p2 = fuju_param(2u);
            let p3 = fuju_param(3u);
            let tint = fuju_param(4u);
            let ptr = fuju_param(5u);

            let c = p0.xy;
            let hs = p0.zw;
            let bezel_x = p1.x;
            let bezel_y = p1.y;
            let refract_x = p1.z;
            let refract_y = p1.w;
            let zoom_y = p2.x;
            let ovalization = p2.y;
            let arch = p2.z;
            let disp_strength = p2.w;
            let lens_opacity = clamp(p3.x, 0.0, 1.0);
            let is_dark = clamp(p3.y, 0.0, 1.0);
            let vibrancy = p3.z;
            let specular_intensity = p3.w;

            let local_p = (input.position - input.bounds.xy) / s;
            let sd = fuju_arched_capsule_sdf(local_p, c, hs, arch);
            let mask = clamp(0.5 - sd * s, 0.0, 1.0);

            let sh_sd = fuju_arched_capsule_sdf(local_p - vec2<f32>(0.0, 3.0), c, hs, arch);
            let shadow_a = exp(-max(sh_sd, 0.0) / 7.5) * (1.0 - mask) * mix(0.15, 0.26, is_dark) * lens_opacity;
            if (mask <= 0.001) {
                return vec4<f32>(0.0, 0.0, 0.0, shadow_a);
            }

            let eps = 0.75;
            let gx = fuju_arched_capsule_sdf(local_p + vec2<f32>(eps, 0.0), c, hs, arch) - fuju_arched_capsule_sdf(local_p - vec2<f32>(eps, 0.0), c, hs, arch);
            let gy = fuju_arched_capsule_sdf(local_p + vec2<f32>(0.0, eps), c, hs, arch) - fuju_arched_capsule_sdf(local_p - vec2<f32>(0.0, eps), c, hs, arch);
            let grad = vec2<f32>(gx, gy);
            let grad_len = length(grad);
            let rim_normal = select(vec2<f32>(0.0, 0.0), grad / max(grad_len, 1e-4), grad_len > 1e-4);

            let ehs = vec2<f32>(hs.x, hs.y * (1.0 + arch));
            let e_raw = (local_p - c) / max(ehs * ehs, vec2<f32>(1.0, 1.0));
            let e_len = length(e_raw);
            let e_norm = select(rim_normal, e_raw / max(e_len, 1e-5), e_len > 1e-5);
            let mix_n = mix(rim_normal, e_norm, clamp(ovalization, 0.0, 0.8));
            let mix_len = length(mix_n);
            let lens_normal = select(rim_normal, mix_n / max(mix_len, 1e-5), mix_len > 1e-5);

            let d = max(-sd, 0.0);

            let wx = rim_normal.x * rim_normal.x;
            let wy = rim_normal.y * rim_normal.y;
            let eff_bezel = max(bezel_x * wx + bezel_y * wy, 1.0);
            let eff_refract = refract_x * wx + refract_y * wy;
            let t = clamp(1.0 - d / eff_bezel, 0.0, 1.0);
            let prof = 1.0 - sqrt(max(0.0, 1.0 - t * t));

            let dy = local_p.y - c.y;
            let uy = abs(dy) / max(ehs.y, 1.0);
            let uy2 = uy * uy;
            let zy = 1.0 + zoom_y * uy2 / (0.32 + uy2);
            let base_pt = vec2<f32>(local_p.x, c.y + dy * zy);

            let off = -lens_normal * (eff_refract * prof);
            let inv_w = vec3<f32>(0.57142857, 0.4, 0.57142857);
            let disp = disp_strength * clamp(1.0 - d / max(eff_bezel * 1.05, 1.0), 0.0, 1.0);

            var rgb = vec3<f32>(0.0, 0.0, 0.0);
            if (disp <= 0.01 || dot(off, off) <= 0.0025) {
                rgb = fuju_sample_backdrop_rgb(input.bounds.xy + (base_pt + off) * s, tint.rgb);
            } else {
                var acc = vec3<f32>(0.0, 0.0, 0.0);
                for (var i = 0u; i < 5u; i = i + 1u) {
                    let st = f32(i) * 0.5 - 1.0;
                    let w = max(vec3<f32>(0.0, 0.0, 0.0), vec3<f32>(1.0, 1.0, 1.0) - abs(vec3<f32>(st, st, st) - vec3<f32>(1.0, 0.0, -1.0)) / 1.2);
                    let s_rgb = fuju_sample_backdrop_rgb(input.bounds.xy + (base_pt + off * (1.0 + disp * st)) * s, tint.rgb);
                    acc = acc + s_rgb * w;
                }
                rgb = clamp(acc * inv_w, vec3<f32>(0.0, 0.0, 0.0), vec3<f32>(1.0, 1.0, 1.0));
            }

            let luma = dot(rgb, vec3<f32>(0.2126, 0.7152, 0.0722));
            rgb = clamp(mix(vec3<f32>(luma, luma, luma), rgb, vibrancy), vec3<f32>(0.0, 0.0, 0.0), vec3<f32>(1.0, 1.0, 1.0));
            rgb = mix(rgb, tint.rgb, clamp(tint.a, 0.0, 1.0));
            let men = clamp(1.0 - d / 11.0, 0.0, 1.0);
            rgb = rgb * (1.0 - mix(0.06, 0.12, is_dark) * men * men);

            let litness = dot(rim_normal, vec2<f32>(-0.65, -0.76));
            let al = abs(litness);
            let lobe = al * al * al;
            let hairline = 1.0 - clamp((d - 0.5) / 1.1, 0.0, 1.0);
            let inset = max(0.0, d - 1.1);
            let rim_light = (mix(0.40, 0.46, is_dark) * lobe + 0.13) * (0.68 * exp(-inset / 1.6) + 0.20 * exp(-inset / 7.5)) * (1.0 - hairline) * specular_intensity;
            var ptr_edge_glow = 0.0;
            if (ptr.w > 0.5 && ptr.z > 0.001) {
                let d_ptr = length(local_p - ptr.xy);
                let r_ptr = max(min(hs.x, hs.y) * 1.1, 28.0);
                ptr_edge_glow = exp(-(d_ptr * d_ptr) / (r_ptr * r_ptr)) * exp(-d / 16.0) * (1.0 - hairline) * ptr.z * 0.24;
            }
            let across = max(1.0 - litness * litness, 0.0);
            let hairline_shade = mix(0.22, 0.28, is_dark) * (0.30 + 0.70 * across * sqrt(across)) * hairline;
            let rim_add = rim_light + ptr_edge_glow;
            rgb = max(clamp(rgb + vec3<f32>(rim_add, rim_add, rim_add), vec3<f32>(0.0, 0.0, 0.0), vec3<f32>(1.0, 1.0, 1.0)) - vec3<f32>(hairline_shade, hairline_shade, hairline_shade), vec3<f32>(0.0, 0.0, 0.0));

            return mix(vec4<f32>(0.0, 0.0, 0.0, shadow_a), vec4<f32>(rgb, 1.0), mask * lens_opacity);
        }
        """u8,
        """
        inline float _fuju_arched_capsule_sdf(float2 p, float2 c, float2 hs, float arch) {
            float dx = p.x - c.x;
            float dy = p.y - c.y;
            float u = clamp(dx / max(hs.x, 1.0f), -1.0f, 1.0f);
            float om = max(1.0f - u * u, 0.0f);
            float sy = 1.0f + arch * om * sqrt(om);
            float r = min(hs.x, hs.y);
            float2 q = abs(float2(dx, dy / sy)) - hs + float2(r, r);
            return (length(max(q, float2(0.0f, 0.0f))) + min(max(q.x, q.y), 0.0f) - r) * sy;
        }

        inline float3 _fuju_sample_backdrop_rgb(float2 phys_pos, float3 fallback_rgb, FUJU_EFFECT_PARAMS) {
            float4 s0 = fuju_input0(phys_pos);
            return s0.a > 0.0005f ? (s0.rgb / max(s0.a, 0.0005f)) : fallback_rgb;
        }

        float4 fuju_effect(EffectInput input) {
            float s = max(input.scale, 0.0001f);
            float4 p0 = fuju_param(0u);
            float4 p1 = fuju_param(1u);
            float4 p2 = fuju_param(2u);
            float4 p3 = fuju_param(3u);
            float4 tint = fuju_param(4u);
            float4 ptr = fuju_param(5u);

            float2 c = p0.xy;
            float2 hs = p0.zw;
            float bezel_x = p1.x;
            float bezel_y = p1.y;
            float refract_x = p1.z;
            float refract_y = p1.w;
            float zoom_y = p2.x;
            float ovalization = p2.y;
            float arch = p2.z;
            float disp_strength = p2.w;
            float lens_opacity = clamp(p3.x, 0.0f, 1.0f);
            float is_dark = clamp(p3.y, 0.0f, 1.0f);
            float vibrancy = p3.z;
            float specular_intensity = p3.w;

            float2 local_p = (input.position - input.bounds.xy) / s;
            float sd = _fuju_arched_capsule_sdf(local_p, c, hs, arch);
            float mask = clamp(0.5f - sd * s, 0.0f, 1.0f);

            float sh_sd = _fuju_arched_capsule_sdf(local_p - float2(0.0f, 3.0f), c, hs, arch);
            float shadow_a = exp(-max(sh_sd, 0.0f) / 7.5f) * (1.0f - mask) * mix(0.15f, 0.26f, is_dark) * lens_opacity;
            if (mask <= 0.001f) {
                return float4(0.0f, 0.0f, 0.0f, shadow_a);
            }

            float eps = 0.75f;
            float gx = _fuju_arched_capsule_sdf(local_p + float2(eps, 0.0f), c, hs, arch) - _fuju_arched_capsule_sdf(local_p - float2(eps, 0.0f), c, hs, arch);
            float gy = _fuju_arched_capsule_sdf(local_p + float2(0.0f, eps), c, hs, arch) - _fuju_arched_capsule_sdf(local_p - float2(0.0f, eps), c, hs, arch);
            float2 grad = float2(gx, gy);
            float grad_len = length(grad);
            float2 rim_normal = grad_len > 1e-4f ? (grad / max(grad_len, 1e-4f)) : float2(0.0f, 0.0f);

            float2 ehs = float2(hs.x, hs.y * (1.0f + arch));
            float2 e_raw = (local_p - c) / max(ehs * ehs, float2(1.0f, 1.0f));
            float e_len = length(e_raw);
            float2 e_norm = e_len > 1e-5f ? (e_raw / max(e_len, 1e-5f)) : rim_normal;
            float2 mix_n = mix(rim_normal, e_norm, clamp(ovalization, 0.0f, 0.8f));
            float mix_len = length(mix_n);
            float2 lens_normal = mix_len > 1e-5f ? (mix_n / max(mix_len, 1e-5f)) : rim_normal;

            float d = max(-sd, 0.0f);

            float wx = rim_normal.x * rim_normal.x;
            float wy = rim_normal.y * rim_normal.y;
            float eff_bezel = max(bezel_x * wx + bezel_y * wy, 1.0f);
            float eff_refract = refract_x * wx + refract_y * wy;
            float t = clamp(1.0f - d / eff_bezel, 0.0f, 1.0f);
            float prof = 1.0f - sqrt(max(0.0f, 1.0f - t * t));

            float dy = local_p.y - c.y;
            float uy = abs(dy) / max(ehs.y, 1.0f);
            float uy2 = uy * uy;
            float zy = 1.0f + zoom_y * uy2 / (0.32f + uy2);
            float2 base_pt = float2(local_p.x, c.y + dy * zy);

            float2 off = -lens_normal * (eff_refract * prof);
            float3 inv_w = float3(0.57142857f, 0.4f, 0.57142857f);
            float disp = disp_strength * clamp(1.0f - d / max(eff_bezel * 1.05f, 1.0f), 0.0f, 1.0f);

            float3 rgb = float3(0.0f, 0.0f, 0.0f);
            if (disp <= 0.01f || dot(off, off) <= 0.0025f) {
                rgb = _fuju_sample_backdrop_rgb(input.bounds.xy + (base_pt + off) * s, tint.rgb, FUJU_EFFECT_ARGS);
            } else {
                float3 acc = float3(0.0f, 0.0f, 0.0f);
                for (uint i = 0u; i < 5u; i++) {
                    float st = float(i) * 0.5f - 1.0f;
                    float3 w = max(float3(0.0f, 0.0f, 0.0f), float3(1.0f, 1.0f, 1.0f) - abs(float3(st, st, st) - float3(1.0f, 0.0f, -1.0f)) / 1.2f);
                    float3 s_rgb = _fuju_sample_backdrop_rgb(input.bounds.xy + (base_pt + off * (1.0f + disp * st)) * s, tint.rgb, FUJU_EFFECT_ARGS);
                    acc = acc + s_rgb * w;
                }
                rgb = clamp(acc * inv_w, float3(0.0f, 0.0f, 0.0f), float3(1.0f, 1.0f, 1.0f));
            }

            float luma = dot(rgb, float3(0.2126f, 0.7152f, 0.0722f));
            rgb = clamp(mix(float3(luma, luma, luma), rgb, vibrancy), float3(0.0f, 0.0f, 0.0f), float3(1.0f, 1.0f, 1.0f));
            rgb = mix(rgb, tint.rgb, clamp(tint.a, 0.0f, 1.0f));
            float men = clamp(1.0f - d / 11.0f, 0.0f, 1.0f);
            rgb = rgb * (1.0f - mix(0.06f, 0.12f, is_dark) * men * men);

            float litness = dot(rim_normal, float2(-0.65f, -0.76f));
            float al = abs(litness);
            float lobe = al * al * al;
            float hairline = 1.0f - clamp((d - 0.5f) / 1.1f, 0.0f, 1.0f);
            float inset = max(0.0f, d - 1.1f);
            float rim_light = (mix(0.40f, 0.46f, is_dark) * lobe + 0.13f) * (0.68f * exp(-inset / 1.6f) + 0.20f * exp(-inset / 7.5f)) * (1.0f - hairline) * specular_intensity;
            float ptr_edge_glow = 0.0f;
            if (ptr.w > 0.5f && ptr.z > 0.001f) {
                float d_ptr = length(local_p - ptr.xy);
                float r_ptr = max(min(hs.x, hs.y) * 1.1f, 28.0f);
                ptr_edge_glow = exp(-(d_ptr * d_ptr) / (r_ptr * r_ptr)) * exp(-d / 16.0f) * (1.0f - hairline) * ptr.z * 0.24f;
            }
            float across = max(1.0f - litness * litness, 0.0f);
            float hairline_shade = mix(0.22f, 0.28f, is_dark) * (0.30f + 0.70f * across * sqrt(across)) * hairline;
            float rim_add = rim_light + ptr_edge_glow;
            rgb = max(clamp(rgb + float3(rim_add, rim_add, rim_add), float3(0.0f, 0.0f, 0.0f), float3(1.0f, 1.0f, 1.0f)) - float3(hairline_shade, hairline_shade, hairline_shade), float3(0.0f, 0.0f, 0.0f));

            return mix(float4(0.0f, 0.0f, 0.0f, shadow_a), float4(rgb, 1.0f), mask * lens_opacity);
        }
        """u8,
        """
        float _fuju_arched_capsule_sdf(float2 p, float2 c, float2 hs, float arch)
        {
            float dx = p.x - c.x;
            float dy = p.y - c.y;
            float u = clamp(dx / max(hs.x, 1.0), -1.0, 1.0);
            float om = max(1.0 - u * u, 0.0);
            float sy = 1.0 + arch * om * sqrt(om);
            float r = min(hs.x, hs.y);
            float2 q = abs(float2(dx, dy / sy)) - hs + float2(r, r);
            return (length(max(q, float2(0.0, 0.0))) + min(max(q.x, q.y), 0.0) - r) * sy;
        }

        float3 _fuju_sample_backdrop_rgb(float2 phys_pos, float3 fallback_rgb)
        {
            float4 s0 = fuju_input0(phys_pos);
            return s0.a > 0.0005 ? (s0.rgb / max(s0.a, 0.0005)) : fallback_rgb;
        }

        float4 fuju_effect(EffectInput input)
        {
            float s = max(input.scale, 0.0001);
            float4 p0 = fuju_param(0u);
            float4 p1 = fuju_param(1u);
            float4 p2 = fuju_param(2u);
            float4 p3 = fuju_param(3u);
            float4 tint = fuju_param(4u);
            float4 ptr = fuju_param(5u);

            float2 c = p0.xy;
            float2 hs = p0.zw;
            float bezel_x = p1.x;
            float bezel_y = p1.y;
            float refract_x = p1.z;
            float refract_y = p1.w;
            float zoom_y = p2.x;
            float ovalization = p2.y;
            float arch = p2.z;
            float disp_strength = p2.w;
            float lens_opacity = clamp(p3.x, 0.0, 1.0);
            float is_dark = clamp(p3.y, 0.0, 1.0);
            float vibrancy = p3.z;
            float specular_intensity = p3.w;

            float2 local_p = (input.position - input.bounds.xy) / s;
            float sd = _fuju_arched_capsule_sdf(local_p, c, hs, arch);
            float mask = clamp(0.5 - sd * s, 0.0, 1.0);

            float sh_sd = _fuju_arched_capsule_sdf(local_p - float2(0.0, 3.0), c, hs, arch);
            float shadow_a = exp(-max(sh_sd, 0.0) / 7.5) * (1.0 - mask) * lerp(0.15, 0.26, is_dark) * lens_opacity;
            if (mask <= 0.001)
                return float4(0.0, 0.0, 0.0, shadow_a);

            float eps = 0.75;
            float gx = _fuju_arched_capsule_sdf(local_p + float2(eps, 0.0), c, hs, arch) - _fuju_arched_capsule_sdf(local_p - float2(eps, 0.0), c, hs, arch);
            float gy = _fuju_arched_capsule_sdf(local_p + float2(0.0, eps), c, hs, arch) - _fuju_arched_capsule_sdf(local_p - float2(0.0, eps), c, hs, arch);
            float2 grad = float2(gx, gy);
            float grad_len = length(grad);
            float2 rim_normal = grad_len > 1e-4 ? (grad / max(grad_len, 1e-4)) : float2(0.0, 0.0);

            float2 ehs = float2(hs.x, hs.y * (1.0 + arch));
            float2 e_raw = (local_p - c) / max(ehs * ehs, float2(1.0, 1.0));
            float e_len = length(e_raw);
            float2 e_norm = e_len > 1e-5 ? (e_raw / max(e_len, 1e-5)) : rim_normal;
            float2 mix_n = lerp(rim_normal, e_norm, clamp(ovalization, 0.0, 0.8));
            float mix_len = length(mix_n);
            float2 lens_normal = mix_len > 1e-5 ? (mix_n / max(mix_len, 1e-5)) : rim_normal;

            float d = max(-sd, 0.0);

            float wx = rim_normal.x * rim_normal.x;
            float wy = rim_normal.y * rim_normal.y;
            float eff_bezel = max(bezel_x * wx + bezel_y * wy, 1.0);
            float eff_refract = refract_x * wx + refract_y * wy;
            float t = clamp(1.0 - d / eff_bezel, 0.0, 1.0);
            float prof = 1.0 - sqrt(max(0.0, 1.0 - t * t));

            float dy = local_p.y - c.y;
            float uy = abs(dy) / max(ehs.y, 1.0);
            float uy2 = uy * uy;
            float zy = 1.0 + zoom_y * uy2 / (0.32 + uy2);
            float2 base_pt = float2(local_p.x, c.y + dy * zy);

            float2 off = -lens_normal * (eff_refract * prof);
            float3 inv_w = float3(0.57142857, 0.4, 0.57142857);
            float disp = disp_strength * clamp(1.0 - d / max(eff_bezel * 1.05, 1.0), 0.0, 1.0);

            float3 rgb = float3(0.0, 0.0, 0.0);
            if (disp <= 0.01 || dot(off, off) <= 0.0025)
            {
                rgb = _fuju_sample_backdrop_rgb(input.bounds.xy + (base_pt + off) * s, tint.rgb);
            }
            else
            {
                float3 acc = float3(0.0, 0.0, 0.0);
                [unroll]
                for (uint i = 0u; i < 5u; i++)
                {
                    float st = (float)i * 0.5 - 1.0;
                    float3 w = max(float3(0.0, 0.0, 0.0), float3(1.0, 1.0, 1.0) - abs(float3(st, st, st) - float3(1.0, 0.0, -1.0)) / 1.2);
                    float3 s_rgb = _fuju_sample_backdrop_rgb(input.bounds.xy + (base_pt + off * (1.0 + disp * st)) * s, tint.rgb);
                    acc = acc + s_rgb * w;
                }
                rgb = clamp(acc * inv_w, float3(0.0, 0.0, 0.0), float3(1.0, 1.0, 1.0));
            }

            float luma = dot(rgb, float3(0.2126, 0.7152, 0.0722));
            rgb = clamp(lerp(float3(luma, luma, luma), rgb, vibrancy), float3(0.0, 0.0, 0.0), float3(1.0, 1.0, 1.0));
            rgb = lerp(rgb, tint.rgb, clamp(tint.a, 0.0, 1.0));
            float men = clamp(1.0 - d / 11.0, 0.0, 1.0);
            rgb = rgb * (1.0 - lerp(0.06, 0.12, is_dark) * men * men);

            float litness = dot(rim_normal, float2(-0.65, -0.76));
            float al = abs(litness);
            float lobe = al * al * al;
            float hairline = 1.0 - clamp((d - 0.5) / 1.1, 0.0, 1.0);
            float inset = max(0.0, d - 1.1);
            float rim_light = (lerp(0.40, 0.46, is_dark) * lobe + 0.13) * (0.68 * exp(-inset / 1.6) + 0.20 * exp(-inset / 7.5)) * (1.0 - hairline) * specular_intensity;
            float ptr_edge_glow = 0.0;
            if (ptr.w > 0.5 && ptr.z > 0.001)
            {
                float d_ptr = length(local_p - ptr.xy);
                float r_ptr = max(min(hs.x, hs.y) * 1.1, 28.0);
                ptr_edge_glow = exp(-(d_ptr * d_ptr) / (r_ptr * r_ptr)) * exp(-d / 16.0) * (1.0 - hairline) * ptr.z * 0.24;
            }
            float across = max(1.0 - litness * litness, 0.0);
            float hairline_shade = lerp(0.22, 0.28, is_dark) * (0.30 + 0.70 * across * sqrt(across)) * hairline;
            float rim_add = rim_light + ptr_edge_glow;
            rgb = max(clamp(rgb + float3(rim_add, rim_add, rim_add), float3(0.0, 0.0, 0.0), float3(1.0, 1.0, 1.0)) - float3(hairline_shade, hairline_shade, hairline_shade), float3(0.0, 0.0, 0.0));

            return lerp(float4(0.0, 0.0, 0.0, shadow_a), float4(rgb, 1.0), mask * lens_opacity);
        }
        """u8);
}
