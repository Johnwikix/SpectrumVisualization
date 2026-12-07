using System;
using System.IO;
namespace WinExSpectrumTest.Rendering;
internal static class ColorOutputShaderSource
{
    internal const string Source = """
        Texture2D<float4> image : register(t0);
        Texture2D<float4> unfilteredScene : register(t1);
        SamplerState sampleImage : register(s0);
        // 0: legacy, 1: scene highlights, 2: Machi light cores, 3: smooth diffuse-white transition.
        cbuffer Output : register(b0) { float hdr; float whiteNits; float peakNits; float highlightMode; float2 inverseSize; };
        void VS(uint id : SV_VertexID, out float4 position : SV_Position, out float2 uv : TEXCOORD0) {
            float2 xy = float2((id << 1) & 2, id & 2);
            position = float4(xy * 2 - 1, 0, 1); uv = float2(xy.x, 1 - xy.y);
        }
        float MaxChannel(float3 c) {
            return max(c.r,max(c.g,c.b));
        }
        float3 ToRec2020(float3 c) {
            return float3(dot(c,float3(.627404,.329283,.0433136)),
                dot(c,float3(.069097,.919540,.0113612)),dot(c,float3(.0163916,.0880132,.895595)));
        }
        float3 MapLegacyHdr(float3 c) {
            c *= whiteNits;
            float high = MaxChannel(c);
            if (high > whiteNits) {
                float headroom = max(peakNits-whiteNits,.001);
                float mapped = whiteNits + headroom*(1-exp(-(high-whiteNits)/headroom));
                c *= min(mapped,peakNits)/max(high,.001);
            }
            return c;
        }
        float3 MapBrightness(float3 c) {
            c = max(c,0);
            if (highlightMode < .5) return hdr > .5 ? MapLegacyHdr(c) : saturate(c);

            float high = MaxChannel(c);
            if (hdr < .5) {
                if (high <= 1) return c;
                // Keep diffuse colors intact, and fit over-white colors without independent channel clipping.
                return lerp(c/high,1,(high-1)/(high+3));
            }

            float3 display = ToRec2020(c);
            if (high <= 1) return display*whiteNits;

            // Allocate a fixed scene range to the configured headroom independently of diffuse exposure.
            float aboveWhite = high-1;
            float t = saturate(aboveWhite/3);
            float highlight = t*(2-t);
            float headroom = peakNits-whiteNits;
            float displayPeak = MaxChannel(display);
            const float transitionWidth = .25;
            if (highlightMode == 3 && aboveWhite < transitionWidth && headroom > 0) {
                // Match the diffuse slope at white. The correction and its slope vanish at the far edge.
                float u = aboveWhite/transitionWidth;
                float fade = 1-u;
                const float shoulderSlope = 2.0/3.0;
                float slopeDifference = (whiteNits*displayPeak/high)/headroom - shoulderSlope;
                // With little headroom, damp positive corrections to keep brightness increasing.
                float damping = 1+3*u*max(0,slopeDifference/shoulderSlope);
                highlight += aboveWhite*slopeDifference*fade*fade/damping;
            }
            float3 diffuse = display*(whiteNits/high);
            float3 emission = display*(headroom*highlight/displayPeak);
            return min(diffuse+emission,peakNits);
        }
        float3 EncodeSrgb(float3 c) {
            return lerp(c*12.92,1.055*pow(max(c,0),1.0/2.4)-.055,step(.0031308,c));
        }
        float3 PQ(float3 nits) {
            float3 y = pow(max(nits,0)/10000,2610.0/16384);
            return pow((3424.0/4096+(2413.0/128)*y)/(1+(2392.0/128)*y),2523.0/32);
        }
        float4 EncodeMapped(float3 c, float2 pixel, float4 peakSource) {
            float peakCoverage = 0;
            if (hdr > .5) {
                if (highlightMode < .5) c = ToRec2020(c);
                if (highlightMode == 2) {
                    peakCoverage = saturate(1-peakSource.a);
                    float headroom = peakNits-whiteNits;
                    if (peakCoverage > 0 && headroom > 0) {
                        float3 tint = ToRec2020(max(peakSource.rgb,0));
                        float high = MaxChannel(tint);
                        // The core can use the available headroom and keeps its source tint.
                        tint = high > .0001 ? lerp(tint/high,1,.20) : 1;
                        c += min(max(peakNits*tint-c,0),headroom)*peakCoverage;
                    }
                }
                c = PQ(c);
            } else c = EncodeSrgb(c);
            float noise = frac(52.9829189*frac(dot(pixel,float2(.06711056,.00583715))))-.5;
            return float4(saturate(c+(1-peakCoverage)*noise/1023),1);
        }
        float4 ReadPeakSource(float2 uv) {
            // AA alpha holds edge luminance. The original scene carries core coverage and color.
            [branch] if (highlightMode == 2)
                return unfilteredScene.SampleLevel(sampleImage,uv,0);
            return float4(0,0,0,1);
        }
        float4 Encode(float4 p : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
            float4 scene = image.SampleLevel(sampleImage,uv,0);
            return EncodeMapped(MapBrightness(scene.rgb),p.xy,scene);
        }
        float4 PrepareAA(float4 p : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
            float3 c = MapBrightness(image.SampleLevel(sampleImage,uv,0).rgb);
            c = sqrt(saturate(c/(hdr > .5 ? peakNits : 1)));
            float3 luma = hdr > .5 && highlightMode > .5 ? float3(.2627,.6780,.0593) : float3(.299,.587,.114);
            return float4(c,dot(c,luma));
        }
        float4 EncodePrepared(float4 p : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
            float3 c = image.SampleLevel(sampleImage,uv,0).rgb;
            return EncodeMapped(c*c*(hdr > .5 ? peakNits : 1),p.xy,ReadPeakSource(uv));
        }
        """;

    private const string AntialiasSource = """
        float4 EncodeAA(float4 p : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
            FxaaTex tex = { sampleImage, image };
            float minimumEdge = .0312 * (hdr > .5 ? sqrt(whiteNits/peakNits) : 1);
            float3 c = FxaaPixelShader(uv,0,tex,tex,tex,tex,inverseSize,0,0,0,.5,.166,minimumEdge,0,0,0,0).rgb;
            return EncodeMapped(c*c*(hdr > .5 ? peakNits : 1),p.xy,ReadPeakSource(uv));
        }
        """;

    internal static string Fxaa()
    {
        using var stream = typeof(ColorOutputShaderSource).Assembly.GetManifestResourceStream("Spectrum.Fxaa3_11.h")
            ?? throw new InvalidOperationException("The embedded FXAA shader is missing.");
        using var reader = new StreamReader(stream);
        return "#define FXAA_PC 1\n#define FXAA_HLSL_5 1\n#define FXAA_QUALITY__PRESET 12\n" + reader.ReadToEnd() + "\n" + Source + AntialiasSource;
    }
}
