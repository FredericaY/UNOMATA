Shader "UNOMATA/UI/PauseBlur"
{
    Properties { _MainTex ("Texture", 2D) = "white" {} _Radius ("Radius", Float) = 1.6 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex;
        float4 _MainTex_TexelSize;
        float _Radius;
        v2f_img Vertex(appdata_img input)
        {
            v2f_img output=vert_img(input);
            #if UNITY_UV_STARTS_AT_TOP
            if(_MainTex_TexelSize.y<0) output.uv.y=1-output.uv.y;
            #endif
            return output;
        }
        fixed4 Blur(float2 uv,float2 direction)
        {
            float2 stepSize=abs(_MainTex_TexelSize.xy)*direction*_Radius;
            fixed4 color=tex2D(_MainTex,uv)*0.227027;
            color+=(tex2D(_MainTex,uv+stepSize)+tex2D(_MainTex,uv-stepSize))*0.194595;
            color+=(tex2D(_MainTex,uv+stepSize*2)+tex2D(_MainTex,uv-stepSize*2))*0.121622;
            color+=(tex2D(_MainTex,uv+stepSize*3)+tex2D(_MainTex,uv-stepSize*3))*0.054054;
            color+=(tex2D(_MainTex,uv+stepSize*4)+tex2D(_MainTex,uv-stepSize*4))*0.016216;
            color.a=1;
            return color;
        }
        fixed4 Horizontal(v2f_img i):SV_Target { return Blur(i.uv,float2(1,0)); }
        fixed4 Vertical(v2f_img i):SV_Target { return Blur(i.uv,float2(0,1)); }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Horizontal
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Vertical
            ENDCG
        }
    }
}
