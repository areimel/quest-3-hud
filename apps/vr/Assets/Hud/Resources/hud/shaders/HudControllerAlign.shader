// See-through controller model for the alignment diagnostic: a faint fill and a bright edge where the
// surface turns away from the eye. A depth-only pass goes first so inner faces do not show through.
// Premultiplied, like the HUD shaders, so the alpha written over passthrough is right.

Shader "Hud/Controller Alignment"
{
    Properties
    {
        _Color ("Colour", Color) = (0,1,1,1)
    }

    SubShader
    {
        // After the HUD, so the model's depth cannot cut holes in it.
        Tags
        {
            "Queue"="Transparent+100"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
        }

        CGINCLUDE
        #include "UnityCG.cginc"

        struct appdata_t
        {
            float4 vertex : POSITION;
            float3 normal : NORMAL;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct v2f
        {
            float4 vertex : SV_POSITION;
            float3 normal : TEXCOORD0;
            float3 toEye  : TEXCOORD1;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        // Shared by both passes, so their depths match exactly.
        v2f vert(appdata_t v)
        {
            v2f OUT;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_OUTPUT(v2f, OUT);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

            OUT.vertex = UnityObjectToClipPos(v.vertex);
            OUT.normal = UnityObjectToWorldNormal(v.normal);
            OUT.toEye = _WorldSpaceCameraPos - mul(unity_ObjectToWorld, v.vertex).xyz;
            return OUT;
        }
        ENDCG

        // URP draws one pass per light mode, depth first: the two tags below are what make both run.
        Pass
        {
            Name "Depth"
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite On
            ColorMask 0

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            half4 frag(v2f IN) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            Name "Rim"
            Tags { "LightMode"="UniversalForward" }
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            half4 _Color;

            half4 frag(v2f IN) : SV_Target
            {
                half facing = abs(dot(normalize(IN.normal), normalize(IN.toEye)));
                half edge = smoothstep(0.45, 0.85, 1.0 - facing);
                half alpha = lerp(0.1, 0.95, edge);
                return half4(_Color.rgb * alpha, alpha);
            }
            ENDCG
        }
    }
}
