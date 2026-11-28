Shader "Darwin/JellyMembrane"
{
    Properties
    {
        _Color ("Species", Color) = (.35,.95,.6,1)
        _Speed ("Swim", Float) = 0
        _Gulp ("Swallow", Float) = 0
        _Phase ("Cell seed", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            UNITY_INSTANCING_BUFFER_START(Jelly)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(float, _Speed)
                UNITY_DEFINE_INSTANCED_PROP(float, _Gulp)
                UNITY_DEFINE_INSTANCED_PROP(float, _Phase)
            UNITY_INSTANCING_BUFFER_END(Jelly)
            struct A { float4 pos : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float3 world : TEXCOORD0; half3 normal : TEXCOORD1; float3 local : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            V vert(A v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                V o; UNITY_TRANSFER_INSTANCE_ID(v,o);
                float3 p=v.pos.xyz;
                float phase=UNITY_ACCESS_INSTANCED_PROP(Jelly,_Phase);
                float speed=UNITY_ACCESS_INSTANCED_PROP(Jelly,_Speed);
                float gulp=UNITY_ACCESS_INSTANCED_PROP(Jelly,_Gulp);
                float t=_Time.y*3.1+phase;
                // Less than five percent wobble; the rear can stretch but never invert.
                float ripple=sin(p.x*9+t)*sin(p.z*8-t*.7)*.022;
                p += v.normal*(ripple + sin(p.z*9-t*2)*gulp*.018);
                p.z -= (1-smoothstep(-.45,.05,p.z))*speed*.12;
                p.x *= 1+sin(t+p.z*7)*.022*speed;
                o.world=TransformObjectToWorld(p); o.pos=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(v.normal); o.local=p; return o;
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half3 species=UNITY_ACCESS_INSTANCED_PROP(Jelly,_Color).rgb;
                float phase=UNITY_ACCESS_INSTANCED_PROP(Jelly,_Phase);
                float gulp=UNITY_ACCESS_INSTANCED_PROP(Jelly,_Gulp);
                float3 n=normalize(i.normal), view=SafeNormalize(GetCameraPositionWS()-i.world);
                float rim=pow(1-saturate(dot(n,view)),2.4);
                float3 key=normalize(float3(-.6,.85,-.4));
                float diffuse=smoothstep(-.12,.85,dot(n,key));
                float3 halfDir=normalize(view+key);
                float gloss=pow(saturate(dot(n,halfDir)),74)*.72;
                float back=saturate(dot(n,-key));
                float radial=length(i.local.xz-float2(.02,-.12));
                float nucleus=exp(-radial*radial*42)*saturate(n.y)*.55;
                float cells=saturate(sin(i.local.x*37+phase)*sin(i.local.z*31-phase));
                cells*=cells; cells*=cells; cells*=cells; cells*=.1;
                half3 base=species*lerp(half3(.13,.25,.3),half3(.92,1,.81),diffuse);
                base+=species*(nucleus+cells+rim*.24);
                // Cool transmitted edge opposes the warm key; broad dark sides retain volume.
                base+=half3(.24,.83,1)*rim*(.2+back*.6);
                base+=half3(.88,1,.87)*gloss;
                base+=half3(.18,.28,.09)*gulp*.22;
                return half4(base,1);
            }
            ENDHLSL
        }
    }
}
