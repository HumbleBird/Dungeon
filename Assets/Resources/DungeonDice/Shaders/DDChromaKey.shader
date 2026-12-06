// 주사위 렌더 텍스처를 HUD에 그릴 때 배경색(마젠타)을 투명하게 뺀다.
Shader "DungeonDice/ChromaKey"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Key ("Key", Color) = (1, 0, 1, 1)
        _Alpha ("Alpha", Float) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest Always

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _Key;
            float _Alpha;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv);
                float d = distance(c.rgb, _Key.rgb);
                c.a = d < 0.4 ? 0 : _Alpha;
                return c;
            }
            ENDCG
        }
    }
}
