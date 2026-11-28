Shader "Darwin/NutrientOrganelles"
{
    Properties { _Color ("Nutrient", Color) = (.5,1,.7,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Back ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            UNITY_INSTANCING_BUFFER_START(Organelle)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Color)
            UNITY_INSTANCING_BUFFER_END(Organelle)
            struct A { float4 p:POSITION; float3 n:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p:SV_POSITION; half shade:TEXCOORD0; half3 color:TEXCOORD1; };
            V vert(A a)
            {
                UNITY_SETUP_INSTANCE_ID(a);
                V o; o.p=TransformObjectToHClip(a.p.xyz);
                o.shade=saturate(dot(a.n,half3(-.4,.8,-.4)))*.6+.4;
                o.color=UNITY_ACCESS_INSTANCED_PROP(Organelle,_Color).rgb; return o;
            }
            half4 frag(V v):SV_Target { return half4(v.color*v.shade+half3(.05,.11,.08),1); }
            ENDHLSL
        }
    }
}
