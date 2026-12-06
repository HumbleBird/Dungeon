// 유닛 테두리 (뒤집힌 외곽선). 모델 렌더러에 머티리얼로 하나 더 붙여서 쓴다.
// 두께는 화면 픽셀 기준: GameManager가 _DDOutlinePixel(월드 단위 1픽셀 크기)을 매 프레임 넣어 준다.
Shader "DungeonDice/Outline"
{
    Properties
    {
        _OutlineColor ("Color", Color) = (1, 1, 1, 1)
        _Width ("Width (pixels)", Float) = 1.3
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+20" }
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On
            ZTest LEqual

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _OutlineColor;
            float _Width;
            float _DDOutlinePixel;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
            };

            v2f vert (appdata v)
            {
                v2f o;
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 wn = normalize(mul((float3x3)unity_ObjectToWorld, v.normal));
                float px = _DDOutlinePixel > 0 ? _DDOutlinePixel : 0.03;
                wp += wn * px * _Width;
                o.pos = mul(UNITY_MATRIX_VP, float4(wp, 1.0));
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                return fixed4(_OutlineColor.rgb, 1);
            }
            ENDCG
        }
    }
}
