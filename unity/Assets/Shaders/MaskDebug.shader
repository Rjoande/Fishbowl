// Phase 1 test shader: paints a loud flat colour wherever the part's cabin-light
// emissive texture is lit, so the window mask and its UV mapping can be checked
// in game. It is drawn as an extra material over the part's own renderer.
Shader "Fishbowl/MaskDebug"
{
    Properties
    {
        // Copied by the plugin from the part material, tiling/offset included
        _Emissive ("Window mask (part emissive)", 2D) = "black" {}
        _MaskLow ("Mask threshold low", Range(0, 1)) = 0.05
        _MaskHigh ("Mask threshold high", Range(0, 1)) = 0.25
        _ColorOff ("Colour, cabin lights off", Color) = (1, 0, 1, 1)
        _ColorOn ("Colour, cabin lights on", Color) = (0, 1, 1, 1)

        // Normally overridden through part.mpb: ModuleColorChanger writes
        // _EmissiveColor (cabin lights), Part writes _Opacity (editor fading)
        _EmissiveColor ("Cabin light colour (from part.mpb)", Color) = (0, 0, 0, 1)
        _Opacity ("Part opacity (from part.mpb)", Range(0, 1)) = 1
    }

    SubShader
    {
        // Below 2450, like Fishbowl/Glass: Real Windows reads a later queue as transparent
        Tags { "Queue" = "Geometry+2" "RenderType" = "Transparent" "IgnoreProjector" = "True" "ForceNoShadowCasting" = "True" }

        Pass
        {
            ZWrite Off
            ZTest LEqual
            Cull Back
            // Same mesh as the material underneath: pull slightly forward to avoid z-fighting
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _Emissive;
            float4 _Emissive_ST;
            float _MaskLow;
            float _MaskHigh;
            fixed4 _ColorOff;
            fixed4 _ColorOn;
            float4 _EmissiveColor;
            float _Opacity;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _Emissive);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 e = tex2D(_Emissive, i.uv).rgb;
                float mask = smoothstep(_MaskLow, _MaskHigh, max(e.r, max(e.g, e.b)));
                // Cabin lights: any channel of _EmissiveColor counts as "on", fading included
                float lightsOn = saturate(max(_EmissiveColor.r, max(_EmissiveColor.g, _EmissiveColor.b)));
                fixed3 col = lerp(_ColorOff.rgb, _ColorOn.rgb, lightsOn);
                return fixed4(col, mask * _Opacity);
            }
            ENDCG
        }
    }
}
