// 3D 주사위: 면마다 숫자. 조명은 화면 기준 고정 방향(낮/밤과 무관하게 잘 보이게).
// uv  = 면 안의 숫자 상자 좌표 (0~1 안쪽이면 숫자, 밖이면 몸체 색)
// uv2 = 숫자 아틀라스의 칸 (x, y), 숫자가 없는 면은 (-1, -1)
Shader "DungeonDice/Die"
{
    Properties
    {
        _MainTex ("Digits", 2D) = "white" {}
        _Cells ("Atlas Cells", Float) = 8
        _BodyColor ("Body", Color) = (0.95, 0.93, 0.86, 1)
        _PipColor ("Number", Color) = (0.1, 0.08, 0.08, 1)
        _EdgeColor ("Edge", Color) = (0.6, 0.55, 0.5, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Back
            ZWrite On

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Cells;
            float4 _BodyColor, _PipColor, _EdgeColor;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 cell : TEXCOORD1;
                float4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 cell : TEXCOORD1;
                float3 vn : TEXCOORD2;
                float edge : TEXCOORD3;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 wn = UnityObjectToWorldNormal(v.normal);
                o.vn = normalize(mul((float3x3)UNITY_MATRIX_V, wn));
                o.uv = v.uv;
                o.cell = v.cell;
                o.edge = v.color.r;   // 1 = 면의 가장자리 (모서리 음영)
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 L = normalize(float3(-0.35, 0.55, 0.75));
                float lit = saturate(dot(normalize(i.vn), L)) * 0.55 + 0.5;
                float3 col = _BodyColor.rgb;
                col = lerp(col, _EdgeColor.rgb, smoothstep(0.82, 1.0, i.edge) * 0.8);
                if (i.cell.x >= 0)
                {
                    float2 lc = i.uv;
                    if (lc.x >= 0 && lc.y >= 0 && lc.x <= 1 && lc.y <= 1)
                    {
                        float g = tex2D(_MainTex, (i.cell + lc) / _Cells).a;
                        col = lerp(col, _PipColor.rgb, step(0.5, g));
                    }
                }
                return fixed4(col * lit, 1);
            }
            ENDCG
        }
    }
}
