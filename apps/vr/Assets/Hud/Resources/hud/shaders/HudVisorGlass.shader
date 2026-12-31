// The visor glass, the helmet rim and the motes: unlit, premultiplied, one texture sample. The meshes
// are already curved around the eye, so nothing is bent here. Vertex colours and _SmudgeColor are
// linear values, used as they are.

Shader "Hud/Visor Glass"
{
    Properties
    {
        _MainTex ("Smudge", 2D) = "black" {}
        _SmudgeColor ("Smudge light", Vector) = (0,0,0,0)
        // 1 turns the quad into a soft round dot, for motes.
        _Mask ("Dot", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        // The glass is at the wearer's face, in front of everything.
        ZTest Always
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float3 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                float4 color    : COLOR;
                float3 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _SmudgeColor;
            float _Mask;

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_INITIALIZE_OUTPUT(v2f, OUT);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                OUT.vertex = UnityObjectToClipPos(v.vertex);
                OUT.color = v.color;
                OUT.texcoord = v.texcoord;
                return OUT;
            }

            half4 frag(v2f IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                half smudge = tex2D(_MainTex, IN.texcoord.xy).r;
                half4 glass = IN.color;
                glass.rgb += _SmudgeColor.rgb * (smudge * IN.texcoord.z);

                half2 fromMiddle = IN.texcoord.xy * 2.0 - 1.0;
                half soft = saturate(1.0 - dot(fromMiddle, fromMiddle));
                half4 mote = IN.color * (soft * soft);

                return lerp(glass, mote, _Mask);
            }
            ENDCG
        }
    }
}
