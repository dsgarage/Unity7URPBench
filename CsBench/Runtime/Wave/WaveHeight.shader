Shader "Dsgarage/WaveHeight"
{
    Properties
    {
        _Deep ("Deep", Color) = (0.04, 0.16, 0.34, 1)
        _Crest ("Crest", Color) = (0.55, 0.85, 1.0, 1)
        _HeightScale ("HeightScale", Float) = 0.9
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            // LightMode は書かない(ビルトインでは Always、URP では SRPDefaultUnlit として描かれる)
            Cull Off ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Deep, _Crest; float _HeightScale;
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; float h : TEXCOORD1; };
            v2f vert (float4 v : POSITION)
            {
                v2f o; o.pos = UnityObjectToClipPos(v); o.wpos = mul(unity_ObjectToWorld, v).xyz; o.h = v.y; return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(cross(ddy(i.wpos), ddx(i.wpos)));
                if (dot(n, _WorldSpaceCameraPos - i.wpos) < 0) n = -n;
                float3 L = normalize(float3(-0.4, 0.8, -0.3));
                float d = 0.25 + 0.75 * saturate(dot(n, L));
                float k = saturate(i.h * _HeightScale + 0.5);
                return fixed4(lerp(_Deep.rgb, _Crest.rgb, k) * d, 1);
            }
            ENDCG
        }
    }
}
