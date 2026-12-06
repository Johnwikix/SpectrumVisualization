// Zilux2 Wenflash: app cover compositor, wenflashLetterbox.ts, and the screen-space
// print chain in temperaOverlapPrint.ts / sonnetLensFilter.ts / sonnetPrintFilters.ts.
// Ink and CSS artwork are composed in sRGB and converted once by Stage.CopyPS.
// NativeLyric.yzw stores RGB shift, contrast and vignette. NativeComposition
// stores matte angle, normalized matte thickness, lens distortion and grain.

float2 WenflashCssSize() {
    return max(Screen.zw / max(Options.z, .01), 1);
}

float4 WenflashCoverSource(float2 uv) {
    if (any(uv < 0) || any(uv > 1)) return 0;
    float2 screen = WenflashCssSize();
    float2 cover = Palette[2].w > .5 ? max(TextureSize.zw, 1) : float2(256, 256);
    float fit = max(screen.x / cover.x, screen.y / cover.y);
    float2 imageUV = (uv - .5) * screen / (cover * fit) + .5;
    if (Palette[2].w > .5) {
        float4 actual = CoverTexture.SampleLevel(LinearClamp, imageUV, 0);
        return float4(actual.rgb * actual.a, actual.a);
    }

    // online/artwork.ts: diagonal fallback disc, top-right white glow and title initial.
    float3 color = lerp(Palette[7].rgb, Palette[6].rgb, saturate((imageUV.x + imageUV.y) * .5));
    float shine = .42 * saturate(1 - length(imageUV - float2(.74, .2)) / .9);
    color = lerp(color, 1, shine);
    if (Palette[6].w > .5 && all(Palette[9].zw > 0)) {
        float2 textUV = (imageUV - Palette[9].xy) / Palette[9].zw;
        if (all(textUV >= 0) && all(textUV <= 1)) {
            float2 tileUV = Palette[8].xy + textUV * Palette[8].zw;
            float distance = AtlasTexture.SampleLevel(LinearClamp, float3(tileUV, Palette[7].w), 0).a;
            color = lerp(color, 1, .92 * saturate((distance - .5) * 18 + .5));
        }
    }
    return float4(color, 1);
}

// CSS blur(34px) has a Gaussian standard deviation of 34 CSS pixels. Spacing
// uses CSS coordinates independent of backing target DPI.
static const float WenflashBlurSpacing = .375;
static const float WenflashBlurSigma = 34;

float4 WenflashCoverHorizontalPS(float4 p : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    float stepX = WenflashBlurSigma * WenflashBlurSpacing / WenflashCssSize().x;
    float4 color = WenflashCoverSource(uv);
    float total = 1;
    [loop] for (int i = 1; i <= 8; ++i) {
        float distance = i * WenflashBlurSpacing;
        float weight = exp(-.5 * distance * distance);
        float2 stepUV = float2(i * stepX, 0);
        color += (WenflashCoverSource(uv + stepUV) + WenflashCoverSource(uv - stepUV)) * weight;
        total += 2 * weight;
    }
    return color / total;
}

float4 WenflashHorizontalSample(float2 uv) {
    if (uv.y < 0 || uv.y > 1) return 0;
    return BackgroundHistoryTexture.SampleLevel(LinearClamp, uv, 0);
}

float4 WenflashCoverVerticalPS(float4 p : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    float stepY = WenflashBlurSigma * WenflashBlurSpacing / WenflashCssSize().y;
    float4 color = WenflashHorizontalSample(uv);
    float total = 1;
    [loop] for (int i = 1; i <= 8; ++i) {
        float distance = i * WenflashBlurSpacing;
        float weight = exp(-.5 * distance * distance);
        float2 stepUV = float2(0, i * stepY);
        color += (WenflashHorizontalSample(uv + stepUV) + WenflashHorizontalSample(uv - stepUV)) * weight;
        total += 2 * weight;
    }
    color /= total;
    float luminance = dot(color.rgb, float3(.213, .715, .072));
    // LyricsView writes the default 92% brightness on the root; CSS evaluates
    // it after the saturated channels have been clipped.
    color.rgb = clamp(luminance + (color.rgb - luminance) * 1.4, 0, color.a) * .92;
    return color;
}

float4 WenflashLetterbox(float2 uv) {
    if (any(uv < 0) || any(uv > 1)) return 0;
    // The source Pixi filter reads a UNorm render texture. Constrain additive
    // glow overlap before it enters the premultiplied matte or page composite.
    float4 ink = saturate(LayerTexture.SampleLevel(LinearClamp, uv + Jitter.xy / Screen.xy, 0));
    if (NativeComposition.y <= 0) return ink;

    float2 css = WenflashCssSize();
    float angle = NativeComposition.x;
    float edge = css.y * .5 - abs(dot((uv - .5) * css, float2(-sin(angle), cos(angle))));
    float thickness = css.y * NativeComposition.y;
    float coverage = smoothstep(0, max(min(3, thickness), .001), thickness - edge);
    ink.rgb = lerp(ink.rgb, max(0, ink.a - ink.rgb), coverage);
    ink.a += coverage * (1 - ink.a);
    return ink;
}

float4 WenflashPrintSample(float2 uv, float2 fragment) {
    float aspect = Screen.z / max(Screen.w, 1);
    float2 centered = (uv - .5) * float2(aspect, 1);
    float radiusSquared = dot(centered, centered);
    float curvature = NativeComposition.z * .32;
    float radialScale = 1 - curvature * radiusSquared + curvature * .16 * radiusSquared * radiusSquared;
    float2 lens = centered * radialScale / float2(aspect, 1) + .5;
    float4 print = WenflashLetterbox(lens);

    // Pixi NoiseFilter adds noise in straight color before returning to premultiplied alpha.
    if (NativeComposition.w > 0) {
        float2 coords = float2(fragment.x, Screen.y - fragment.y) * PostProcess.x;
        float noise = frac(sin(dot(coords, float2(12.9898, 78.233))) * 43758.5453) - .5;
        print.rgb += noise * NativeComposition.w * .35 * print.a;
    }
    if (NativeLyric.z > 0)
        print.rgb = (print.rgb - .5 * print.a) * (1 + NativeLyric.z * .5) + .5 * print.a;
    return print;
}

float4 WenflashPrint(float2 uv, float2 fragment) {
    float4 ink = WenflashPrintSample(uv, fragment);
    if (NativeLyric.y > 0) {
        float2 shift = float2(.9063, .4226) * NativeLyric.y * 3 / WenflashCssSize();
        float4 red = WenflashPrintSample(uv + shift, fragment + shift * Screen.xy);
        float4 blue = WenflashPrintSample(uv - shift, fragment - shift * Screen.xy);
        ink.a = max(ink.a, max(red.a, blue.a));
        ink.rgb = max(ink.rgb * (.84 - saturate(NativeLyric.y) * .18), float3(red.r, ink.g, blue.b));
    }
    if (NativeLyric.w > 0) {
        float2 centered = (uv - .5) * float2(Screen.z / max(Screen.w, 1), 1);
        float vignette = saturate(smoothstep(.52, 1.08, length(centered)) * NativeLyric.w * .6);
        ink = lerp(ink, float4(0, 0, 0, 1), vignette);
    }
    return ink;
}

float4 WenflashCompositePS(float4 p : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    uv -= Jitter.xy / Screen.xy;
    float3 backdrop = Palette[2].rgb;
    float2 artworkUV = (uv - .5) / 1.08 + .5;
    // The two app-bg-fade elements keep fixed stacking order through the crossfade.
    [branch] if (PostProcess.y > 0) {
        float4 first = BackdropTexture.SampleLevel(LinearClamp, artworkUV, 0) * PostProcess.y;
        backdrop = first.rgb + backdrop * (1 - first.a);
    }
    [branch] if (PostProcess.z > 0) {
        float4 second = BackgroundHistoryTexture.SampleLevel(LinearClamp, artworkUV, 0) * PostProcess.z;
        backdrop = second.rgb + backdrop * (1 - second.a);
    }
    float4 ink = WenflashPrint(uv, p.xy);
    return float4(saturate(ink.rgb + backdrop * (1 - ink.a)), 1);
}
