// The outer face of the window glass, drawn after everything opaque: pass 0
// filters what is on the window (the body drawn by Fishbowl/Glass, or an interior
// another mod composited over it), pass 1 adds the reflected environment and the
// sun. The plugin draws both from a command buffer on the flight camera, one
// renderer at a time; this material is never put on a part.
//
// A command buffer gets no reflection probe and no light from Unity, so the
// plugin hands over the probe's cube map and the sun as globals.
//
// Next to Real Windows the glass also covers what that mod opens as a window: its
// mask is wider than the emissive one, and the interior it shows in the ring
// between the two would otherwise be left without glass. The plugin hands over
// its screen-sized hull map while it is the one of the frame being drawn.
Shader "Fishbowl/GlassOver"
{
    Properties
    {
        // Copied by the plugin from the part material, tiling/offset included
        _Emissive ("Window mask (part emissive)", 2D) = "black" {}
        _MaskLow ("Mask threshold low", Range(0, 1)) = 0.6
        _MaskHigh ("Mask threshold high", Range(0, 1)) = 0.85

        // Tint preset: only its hue is used
        _Tint ("Tint", Color) = (0.5, 0.5, 0.5, 1)

        // Glass profile
        _F0 ("Reflectance facing the camera", Range(0, 1)) = 0.1
        _FresnelPower ("Fresnel exponent", Range(1, 10)) = 5
        _Smoothness ("Smoothness", Range(0, 1)) = 0.95
        _ReflectionStrength ("Reflection strength", Range(0, 4)) = 1
        _ReflectionTint ("Tint share of the reflection", Range(0, 1)) = 0.7
        _SunStrength ("Sun highlight strength", Range(0, 4)) = 1
        _Transmission ("Transmission", Range(0, 1)) = 0.7
        _TransmissionTint ("Tint share of what shows through", Range(0, 1)) = 0.5

        // 0 while the part's vessel is in a planet's shadow
        _SunLit ("Vessel in direct sunlight", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "IgnoreProjector" = "True" "ForceNoShadowCasting" = "True" }

        CGINCLUDE
        #include "UnityCG.cginc"
        #include "UnityStandardConfig.cginc"

        sampler2D _Emissive;
        float4 _Emissive_ST;
        float _MaskLow;
        float _MaskHigh;
        float4 _Tint;
        float _F0;
        float _FresnelPower;
        float _Smoothness;
        float _ReflectionStrength;
        float _ReflectionTint;
        float _SunStrength;
        float _Transmission;
        float _TransmissionTint;
        float _SunLit;

        // Globals from the plugin
        float _FishbowlEnvSynthetic;
        float4 _FishbowlUp;
        float _FishbowlHorizonDip;
        float4 _FishbowlSkyColor;
        float4 _FishbowlHorizonColor;
        float4 _FishbowlGroundColor;
        float _FishbowlInteriorExposure;
        samplerCUBE _FishbowlProbe;
        float4 _FishbowlProbe_HDR;
        // Towards the sun, and its colour times intensity (black at night)
        float4 _FishbowlSunDir;
        float4 _FishbowlSunColor;
        // Real Windows' hull map (R part id, G eye depth, B 2 on a window it trusts,
        // A 4 on real transparent glass), point filtered, and whether to use it
        sampler2D_float _FishbowlRWMap;
        float4 _FishbowlRWMapSize;       // 1/width, 1/height, width, height
        float _FishbowlRWMapOn;
        float _FishbowlRWMapFeather;     // pixels; 0 = one sample
        float _FishbowlRWMapFlip;
        float4 _FishbowlRWMapTolerance;  // metres, share of the distance

        struct appdata
        {
            float4 vertex : POSITION;
            float3 normal : NORMAL;
            float2 uv : TEXCOORD0;
        };

        struct v2f
        {
            float4 pos : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 worldPos : TEXCOORD1;
            float3 worldNormal : TEXCOORD2;
            // xy / w: position in the viewport; z: eye depth, as Real Windows writes it
            float4 screenPos : TEXCOORD3;
        };

        float Max3(float3 c)
        {
            return max(c.r, max(c.g, c.b));
        }

        v2f vert (appdata v)
        {
            v2f o;
            o.pos = UnityObjectToClipPos(v.vertex);
            o.uv = TRANSFORM_TEX(v.uv, _Emissive);
            o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
            o.worldNormal = UnityObjectToWorldNormal(v.normal);
            o.screenPos = ComputeScreenPos(o.pos);
            o.screenPos.z = -UnityObjectToViewPos(v.vertex).z;
            return o;
        }

        // 1 where Real Windows' map shows a trusted, painted window at the depth of
        // this fragment: the same hull, not one in front of it or behind it
        float RealWindowsTap(float2 uv, float eye)
        {
            float4 hull = tex2Dlod(_FishbowlRWMap, float4(uv, 0, 0));
            float tolerance = _FishbowlRWMapTolerance.x + eye * _FishbowlRWMapTolerance.y;
            return hull.z > 1.5 && hull.w < 3.5 && abs(hull.y - eye) <= tolerance ? 1.0 : 0.0;
        }

        // The window as Real Windows composites it: its outline softened over five
        // samples exactly as its composite does, so the two edges coincide
        float RealWindowsMask(v2f i)
        {
            float mask = 0;
            UNITY_BRANCH
            if (_FishbowlRWMapOn > 0.5)
            {
                float2 uv = i.screenPos.xy / i.screenPos.w;
                if (_FishbowlRWMapFlip > 0.5)
                    uv.y = 1 - uv.y;
                float eye = i.screenPos.z;
                mask = RealWindowsTap(uv, eye);
                UNITY_BRANCH
                if (_FishbowlRWMapFeather > 0)
                {
                    float2 d = _FishbowlRWMapSize.xy * _FishbowlRWMapFeather;
                    mask = (mask * 4
                        + RealWindowsTap(uv + float2(d.x, 0), eye) + RealWindowsTap(uv - float2(d.x, 0), eye)
                        + RealWindowsTap(uv + float2(0, d.y), eye) + RealWindowsTap(uv - float2(0, d.y), eye)) / 8.0;
                }
            }
            return mask;
        }

        float Mask(v2f i)
        {
            float mask = smoothstep(_MaskLow, _MaskHigh, Max3(tex2D(_Emissive, i.uv).rgb));
            mask = max(mask, RealWindowsMask(i));
            clip(mask - 0.002);
            return mask;
        }

        float3 Hue()
        {
            return _Tint.rgb / max(Max3(_Tint.rgb), 0.001);
        }

        float Fresnel(float3 n, float3 v)
        {
            return _F0 + (1 - _F0) * pow(1 - saturate(dot(n, v)), _FresnelPower);
        }

        // Same gradient as Fishbowl/Glass
        float3 SyntheticEnvironment(float3 dir)
        {
            float h = dot(dir, _FishbowlUp.xyz) + _FishbowlHorizonDip;
            float3 sky = lerp(_FishbowlHorizonColor.rgb, _FishbowlSkyColor.rgb, sqrt(saturate(h / (1 + _FishbowlHorizonDip))));
            float3 ground = lerp(_FishbowlHorizonColor.rgb, _FishbowlGroundColor.rgb, saturate(-h * 4));
            return h >= 0 ? sky : ground;
        }

        float3 Environment(float3 dir, float perceptualRoughness)
        {
            float mip = perceptualRoughness * (1.7 - 0.7 * perceptualRoughness) * UNITY_SPECCUBE_LOD_STEPS;
            float3 probe = DecodeHDR(texCUBElod(_FishbowlProbe, float4(dir, mip)), _FishbowlProbe_HDR);
            float3 synthetic = SyntheticEnvironment(dir) * lerp(0.1, 1, saturate(Max3(_FishbowlSunColor.rgb)));
            return lerp(probe, synthetic, _FishbowlEnvSynthetic);
        }

        // What is on the window, seen through the glass
        float4 fragFilter (v2f i) : SV_Target
        {
            float mask = Mask(i);
            float3 n = normalize(i.worldNormal);
            float3 v = normalize(_WorldSpaceCameraPos - i.worldPos);
            float3 through = lerp(float3(1, 1, 1), Hue(), _TransmissionTint) * _Transmission
                * _FishbowlInteriorExposure * (1 - Fresnel(n, v));
            return float4(lerp(float3(1, 1, 1), through, mask), 1);
        }

        // What the glass reflects
        float4 fragReflect (v2f i) : SV_Target
        {
            float mask = Mask(i);
            float3 n = normalize(i.worldNormal);
            float3 v = normalize(_WorldSpaceCameraPos - i.worldPos);
            float fresnel = Fresnel(n, v);
            float3 reflectionTint = lerp(float3(1, 1, 1), Hue(), _ReflectionTint);

            float perceptualRoughness = 1 - _Smoothness;
            float3 reflection = Environment(reflect(-v, n), perceptualRoughness) * reflectionTint * _ReflectionStrength;

            // Main light highlight (Unity's mobile GGX approximation), as in Fishbowl/Glass
            float3 l = normalize(_FishbowlSunDir.xyz);
            float3 h = normalize(l + v);
            float nl = saturate(dot(n, l));
            float nh = saturate(dot(n, h));
            float lh = saturate(dot(l, h));
            float roughness = max(perceptualRoughness * perceptualRoughness, 0.002);
            float a2 = roughness * roughness;
            float d = nh * nh * (a2 - 1) + 1;
            float specular = min(a2 / (max(0.1, lh * lh) * (roughness + 0.5) * d * d * 4), 100);
            float sunFresnel = _F0 + (1 - _F0) * pow(1 - lh, 5);
            float3 sun = specular * sunFresnel * nl * _SunLit * _FishbowlSunColor.rgb * reflectionTint * _SunStrength;

            return float4((reflection * fresnel + sun) * mask, 0);
        }
        ENDCG

        Pass
        {
            Name "FILTER"
            ZWrite Off
            ZTest LEqual
            Cull Back
            // Same mesh as the hull: pull slightly forward to avoid z-fighting
            Offset -1, -1
            Blend DstColor Zero
            ColorMask RGB

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragFilter
            #pragma target 3.0
            ENDCG
        }

        Pass
        {
            Name "REFLECT"
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -1
            Blend One One
            ColorMask RGB

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragReflect
            #pragma target 3.0
            ENDCG
        }
    }
}
