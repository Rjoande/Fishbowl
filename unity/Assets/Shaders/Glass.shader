// Dark, tinted, reflective window glass. Drawn as an extra material over the
// part's own renderer; the part's cabin-light emissive texture is the window mask.
// Material values come from Fishbowl.cfg through the plugin; the environment
// settings are shader globals set once per frame by the plugin.
//
// With _Split = 1 this pass draws only the body of the pane: Fishbowl/GlassOver
// then filters whatever ended up on the window (this body, or an interior another
// mod composited over it) and adds the reflection and the sun.
//
// Keep the queue below 2450 and the shader name free of "Transparent": Real
// Windows stops treating a hull renderer as solid when one of its materials
// looks transparent by either test.
Shader "Fishbowl/Glass"
{
    Properties
    {
        // Copied by the plugin from the part material, tiling/offset included
        _Emissive ("Window mask (part emissive)", 2D) = "black" {}
        _MaskLow ("Mask threshold low", Range(0, 1)) = 0.6
        _MaskHigh ("Mask threshold high", Range(0, 1)) = 0.85

        // Tint preset: only its hue is used, brightness comes from the profile
        _Tint ("Tint", Color) = (0.5, 0.5, 0.5, 1)

        // Glass profile
        _BodyColor ("Glass body colour in full light", Color) = (0.02, 0.022, 0.026, 1)
        _F0 ("Reflectance facing the camera", Range(0, 1)) = 0.1
        _FresnelPower ("Fresnel exponent", Range(1, 10)) = 5
        _Smoothness ("Smoothness", Range(0, 1)) = 0.95
        _ReflectionStrength ("Reflection strength", Range(0, 4)) = 1
        _ReflectionTint ("Tint share of the reflection", Range(0, 1)) = 0.7
        _SunStrength ("Sun highlight strength", Range(0, 4)) = 1
        _CabinLightColor ("Cabin light colour", Color) = (1, 0.85, 0.65, 1)
        _CabinLightIntensity ("Cabin light intensity", Range(0, 4)) = 1
        _CabinLightTint ("Tint share of the cabin light", Range(0, 1)) = 0.5
        // What Fishbowl/GlassOver lets through; used here only to undo it on the body
        _Transmission ("Transmission", Range(0, 1)) = 0.7
        _TransmissionTint ("Tint share of what shows through", Range(0, 1)) = 0.5

        // 1 = body only, Fishbowl/GlassOver draws the rest
        _Split ("Body only", Float) = 0

        // 1 = show the sun's shadow on the glass in greys instead of the glass
        _ShadowDebug ("Shadow debug view", Float) = 0

        // Normally overridden through part.mpb: ModuleColorChanger writes
        // _EmissiveColor (cabin lights), Part writes _Opacity (editor fading)
        // and _RimColor/_RimFalloff (editor highlight)
        _EmissiveColor ("Cabin light (from part.mpb)", Color) = (0, 0, 0, 1)
        _Opacity ("Part opacity (from part.mpb)", Range(0, 1)) = 1
        _RimColor ("Highlight colour (from part.mpb)", Color) = (0, 0, 0, 0)
        _RimFalloff ("Highlight falloff (from part.mpb)", Range(0.01, 5)) = 0.1
    }

    SubShader
    {
        // Right after the opaque parts, so the screen-space shadow of the surface
        // underneath still applies; not written to depth, never casts shadows
        Tags { "Queue" = "Geometry+1" "RenderType" = "Transparent" "IgnoreProjector" = "True" "ForceNoShadowCasting" = "True" }

        Pass
        {
            Tags { "LightMode" = "ForwardBase" }

            ZWrite Off
            ZTest LEqual
            Cull Back
            // Same mesh as the material underneath: pull slightly forward to avoid z-fighting
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            sampler2D _Emissive;
            float4 _Emissive_ST;
            float _MaskLow;
            float _MaskHigh;
            float4 _Tint;
            float4 _BodyColor;
            float _F0;
            float _FresnelPower;
            float _Smoothness;
            float _ReflectionStrength;
            float _ReflectionTint;
            float _SunStrength;
            float4 _CabinLightColor;
            float _CabinLightIntensity;
            float _CabinLightTint;
            float _Transmission;
            float _TransmissionTint;
            float _Split;
            float _ShadowDebug;
            float4 _EmissiveColor;
            float _Opacity;
            float4 _RimColor;
            float _RimFalloff;

            // Globals from the plugin: 1 = synthetic gradient instead of the reflection probe
            float _FishbowlEnvSynthetic;
            float4 _FishbowlUp;
            // Sine of the angle between the horizontal and the planet's limb (0 on the ground)
            float _FishbowlHorizonDip;
            float4 _FishbowlSkyColor;
            float4 _FishbowlHorizonColor;
            float4 _FishbowlGroundColor;
            // How bright an interior behind the glass is shown (Fishbowl/GlassOver)
            float _FishbowlInteriorExposure;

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
                SHADOW_COORDS(3)
            };

            float Max3(float3 c)
            {
                return max(c.r, max(c.g, c.b));
            }

            // Sky above the planet's limb, ground (or the planet seen from orbit) below,
            // a soft band in between
            float3 SyntheticEnvironment(float3 dir)
            {
                float h = dot(dir, _FishbowlUp.xyz) + _FishbowlHorizonDip;
                float3 sky = lerp(_FishbowlHorizonColor.rgb, _FishbowlSkyColor.rgb, sqrt(saturate(h / (1 + _FishbowlHorizonDip))));
                float3 ground = lerp(_FishbowlHorizonColor.rgb, _FishbowlGroundColor.rgb, saturate(-h * 4));
                return h >= 0 ? sky : ground;
            }

            float3 Environment(float3 dir, float perceptualRoughness)
            {
                // Same roughness-to-mip mapping as Unity's standard shader
                float mip = perceptualRoughness * (1.7 - 0.7 * perceptualRoughness) * UNITY_SPECCUBE_LOD_STEPS;
                float3 probe = DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, dir, mip), unity_SpecCube0_HDR);
                // The gradient has no light of its own: follow the main light, never fully black
                float3 synthetic = SyntheticEnvironment(dir) * lerp(0.1, 1, saturate(Max3(_LightColor0.rgb)));
                return lerp(probe, synthetic, _FishbowlEnvSynthetic);
            }

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _Emissive);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                TRANSFER_SHADOW(o);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float mask = smoothstep(_MaskLow, _MaskHigh, Max3(tex2D(_Emissive, i.uv).rgb));
                float alpha = mask * _Opacity;
                clip(alpha - 0.002);

                float3 n = normalize(i.worldNormal);
                float3 v = normalize(_WorldSpaceCameraPos - i.worldPos);
                float nv = saturate(dot(n, v));
                float fresnel = _F0 + (1 - _F0) * pow(1 - nv, _FresnelPower);

                // Hue of the tint, brightness taken out
                float3 hue = _Tint.rgb / max(Max3(_Tint.rgb), 0.001);
                float3 reflectionTint = lerp(float3(1, 1, 1), hue, _ReflectionTint);

                float perceptualRoughness = 1 - _Smoothness;
                float3 reflection = Environment(reflect(-v, n), perceptualRoughness) * reflectionTint * _ReflectionStrength;

                // Shadow of the surface below. Unity stores a full shadow as 1 - shadow strength,
                // which KSP keeps below 1 so shadowed parts are not black: spread it back to 0-1,
                // otherwise the sun's peak still saturates in the shade of another part
                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
                float sunShadow = saturate((atten - _LightShadowData.r) / max(1 - _LightShadowData.r, 0.001));

                // Main light highlight (Unity's mobile GGX approximation)
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                float3 h = normalize(l + v);
                float nl = saturate(dot(n, l));
                float nh = saturate(dot(n, h));
                float lh = saturate(dot(l, h));
                float roughness = max(perceptualRoughness * perceptualRoughness, 0.002);
                float a2 = roughness * roughness;
                float d = nh * nh * (a2 - 1) + 1;
                float specular = min(a2 / (max(0.1, lh * lh) * (roughness + 0.5) * d * d * 4), 100);
                float sunFresnel = _F0 + (1 - _F0) * pow(1 - lh, 5);
                float3 sun = specular * sunFresnel * nl * sunShadow * _LightColor0.rgb * reflectionTint * _SunStrength;

                // Seen face-on the glass shows the cabin behind it, lit from outside: KSP's ambient
                // (darker in vacuum) plus the sun (zero at night, KSP fades it below the horizon)
                float3 outsideLight = UNITY_LIGHTMODEL_AMBIENT.rgb + _LightColor0.rgb * sunShadow;
                float3 unlitBody = _BodyColor.rgb * hue * outsideLight;

                // Provisional cabin glow: lights on brighten the body, the rim keeps reflecting
                float lightsOn = saturate(Max3(_EmissiveColor.rgb));
                float3 cabinLight = _CabinLightColor.rgb * lerp(float3(1, 1, 1), hue, _CabinLightTint) * _CabinLightIntensity;
                float3 body = lerp(unlitBody, cabinLight, lightsOn);

                // Editor highlight, as in the stock part shaders
                float3 rim = _RimColor.rgb * pow(1 - nv, _RimFalloff) * _RimColor.a;

                float3 color = body * (1 - fresnel) + reflection * fresnel + sun + rim;

                // Body only: divided by what the later pass multiplies the window by
                // (its 1 - fresnel comes back there), so the two passes add up to the line above
                float3 through = lerp(float3(1, 1, 1), hue, _TransmissionTint) * _Transmission * _FishbowlInteriorExposure;
                float3 bodyOnly = body / max(through, 0.02) + rim;
                color = lerp(color, bodyOnly, _Split);

                color = lerp(color, sunShadow.xxx, _ShadowDebug);
                return fixed4(color, alpha);
            }
            ENDCG
        }
    }
}
