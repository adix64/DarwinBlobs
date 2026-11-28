Shader "Darwin/LivingFace"
{
    Properties
    {
        _Gaze ("Iris direction / independent movement / alertness", Vector) = (0,0,0,0)
        _Blink ("Eyelid opening", Float) = 1
        _Gulp ("Swallow", Float) = 0
        _Phase ("Individual", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+5" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            UNITY_INSTANCING_BUFFER_START(Face)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Gaze)
                UNITY_DEFINE_INSTANCED_PROP(float, _Blink)
                UNITY_DEFINE_INSTANCED_PROP(float, _Gulp)
                UNITY_DEFINE_INSTANCED_PROP(float, _Phase)
            UNITY_INSTANCING_BUFFER_END(Face)
            struct A { float4 pos : POSITION; float3 normal : NORMAL; float2 part : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; half3 color : TEXCOORD0; };
            V vert(A v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float4 gaze = UNITY_ACCESS_INSTANCED_PROP(Face, _Gaze);
                float blink = UNITY_ACCESS_INSTANCED_PROP(Face, _Blink);
                float gulp = UNITY_ACCESS_INSTANCED_PROP(Face, _Gulp);
                float phase = UNITY_ACCESS_INSTANCED_PROP(Face, _Phase);
                float type = v.part.x, side = v.part.y;
                float opening = max(.045, blink + side * sin(phase) * (1-blink) * .065);
                float3 p;
                half3 color;
                if (type > 2.5)
                {
                    p = float3(0,.465,.475) + v.pos.xyz * float3(.24+gulp*.13,.038,.075+gulp*.26);
                    color = half3(.012,.052,.062);
                }
                else
                {
                    float3 center = float3(side*.28,.43,.24);
                    float2 iris = gaze.xy + float2(side*gaze.z, sin(_Time.y*1.9+phase+side)*.0025);
                    if (type < .5)
                    {
                        p = center + v.pos.xyz * float3(.29*(1+gulp*.12),.22,.32);
                        color = half3(.86,.99,.94);
                        half key = saturate(dot(v.normal, normalize(float3(-.55,.85,-.3))));
                        color *= .65 + key*.35;
                        half shine = saturate(v.normal.y); shine *= shine; shine *= shine;
                        color += shine*.08;
                    }
                    else
                    {
                        float height = .109 * sqrt(saturate(1-dot(iris/float2(.16,.18),iris/float2(.16,.18))));
                        float3 irisCenter = center + float3(iris.x,height+.004,iris.y+.02);
                        if (type < 1.5)
                        {
                            float alert = saturate(gaze.w);
                            p = irisCenter + v.pos.xyz*float3(.147-alert*.015,.047,.168-alert*.015);
                            color = half3(.008,.04,.055);
                        }
                        else
                        {
                            p = irisCenter + float3(-.023,.026,.017) + v.pos.xyz*float3(.038,.015,.042);
                            color = half3(.96,1,1);
                        }
                    }
                    p.z = center.z + (p.z-center.z) * opening * (1-gulp*.17);
                }
                V o; o.pos = TransformObjectToHClip(p); o.color = color; return o;
            }
            half4 frag(V i) : SV_Target { return half4(i.color,1); }
            ENDHLSL
        }
    }
}
