Shader "Darwin/HistoryFlagella"
{
    Properties
    {
        _Color ("Species", Color) = (.35,.95,.6,1)
        _Speed ("Swimming", Float) = 0
        _Phase ("Individual", Float) = 0
        _Style ("Ecology", Float) = 0
        _Tail1 ("Recent rear anchor", Vector) = (0,.015,-1.02,0)
        _Tail2 ("Older rear anchor", Vector) = (0,.015,-1.52,0)
        _Tail3 ("Oldest rear anchor", Vector) = (0,.015,-2.17,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ZWrite On Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            UNITY_INSTANCING_BUFFER_START(Flagella)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(float, _Speed)
                UNITY_DEFINE_INSTANCED_PROP(float, _Phase)
                UNITY_DEFINE_INSTANCED_PROP(float, _Style)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Tail1)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Tail2)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Tail3)
            UNITY_INSTANCING_BUFFER_END(Flagella)
            struct A { float4 pos : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; half3 color : TEXCOORD0; };
            V vert(A v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float speed = UNITY_ACCESS_INSTANCED_PROP(Flagella, _Speed);
                float phase = UNITY_ACCESS_INSTANCED_PROP(Flagella, _Phase);
                float style = UNITY_ACCESS_INSTANCED_PROP(Flagella, _Style);
                float3 a = float3(0,.015,-.65);
                float3 b = UNITY_ACCESS_INSTANCED_PROP(Flagella, _Tail1).xyz;
                float3 c = UNITY_ACCESS_INSTANCED_PROP(Flagella, _Tail2).xyz;
                float3 d = UNITY_ACCESS_INSTANCED_PROP(Flagella, _Tail3).xyz;
                float strand = v.uv.y, u = v.uv.x * (1-abs(strand)*.17), w = 1-u;
                float3 center = w*w*w*a + 3*w*w*u*b + 3*w*u*u*c + u*u*u*d;
                float3 tangent = 3*w*w*(b-a)+6*w*u*(c-b)+3*u*u*(d-c);
                tangent.y = 0; tangent = SafeNormalize(tangent+float3(0,0,-.001));
                float3 side = float3(-tangent.z,0,tangent.x);
                float swim = _Time.y*(4.2+speed*4.1)+phase+strand*.94;
                float wave = sin(u*10.5-swim)*(.065+speed*.12)*u;
                wave += sin(u*17.2-swim*.73+phase)*.027*u*u;
                float spread = strand*(.16+u*.22);
                float thickness = style > 4.5 ? 1.4 : style > 2.5 ? 1.15 : 1;
                float3 p = center + side*(v.pos.x*thickness+spread+wave);
                p.y += v.pos.y*thickness + sin(u*9-swim*.83)*.035*u;
                V o; o.pos=TransformObjectToHClip(p);
                half3 tint = UNITY_ACCESS_INSTANCED_PROP(Flagella, _Color).rgb;
                half top = saturate(v.normal.y);
                o.color = tint*(.42+top*.58) + half3(.1,.48,.52)*(.16+u*.21);
                return o;
            }
            half4 frag(V i) : SV_Target { return half4(i.color,1); }
            ENDHLSL
        }
    }
}
