Shader "UNOMATA/Freight03/CloudDeck"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };
            Varyings Vert(float4 pos : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(pos.xyz);
                o.dir = pos.xyz;
                return o;
            }

            float Hash(float2 p)
            {
                float3 p3 = frac(p.xyx * float3(.1031,.1030,.0973));
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x+p3.y)*p3.z);
            }
            float Noise(float2 p)
            {
                float2 i = floor(p), t = frac(p);
                t = t*t*(3.-2.*t);
                return lerp(lerp(Hash(i),Hash(i+float2(1,0)),t.x),
                            lerp(Hash(i+float2(0,1)),Hash(i+1.),t.x),t.y);
            }
            float Cloud(float2 p)
            {
                float f=0., w=.51;
                [unroll] for(int i=0;i<5;i++)
                {
                    f += Noise(p)*w;
                    p=mul(float2x2(1.56,1.29,-1.29,1.56),p)+19.;
                    w*=.515;
                }
                return f;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float3 d = normalize(input.dir);
                float horizon = smoothstep(-.08,.55,d.y);
                float3 sky = lerp(float3(1.06,.84,.74),float3(.19,.43,.83),sqrt(horizon));
                float sun = pow(saturate(dot(d,normalize(float3(-.88,.37,-.26)))),12.);
                sky += sun * float3(.77,.49,.25);
                // Two cloud banks wrap the horizon. Sample the unit sphere to avoid an azimuth seam.
                float2 uv = float2(d.x*.82 + d.z*.59,d.y+.26*d.z-.11*d.x);
                float wisps = Cloud(uv * float2(6,21)+8.);
                sky = lerp(sky,float3(1.1,1.02,.99),.54*smoothstep(.56,.83,wisps));
                [unroll] for (int layer = 0; layer < 2; layer++)
                {
                    float2 p = (uv + layer * 1.7) * (10. - layer*4.);
                    float f = Cloud(p);
                    float level = f - d.y * (3.7 - layer*.65) - (.32 + layer*.42);
                    float light = saturate(.55 + (f-Cloud(p+float2(-.091,.14)))*2.5 - level*.54);
                    float3 cloud = lerp(float3(.53,.62,.83),float3(1.34,1.17,1.02),light);
                    sky = lerp(sky,cloud,smoothstep(-.09,.055,level));
                }
                return half4(sky,1.);
            }
            ENDHLSL
        }
    }
}
