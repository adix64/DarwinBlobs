Shader "Darwin/JellyMembrane"
{
    Properties
    {
        _Color ("Species", Color) = (.35,.95,.6,1)
        _Speed ("Swim", Float) = 0
        _Gulp ("Swallow", Float) = 0
        _Phase ("Cell seed", Float) = 0
        _Tail1 ("Recent trailing membrane", Vector) = (0,0,-.8,0)
        _Tail2 ("Older trailing membrane", Vector) = (0,0,-1.6,0)
        _Tail3 ("Flagellum tip", Vector) = (0,0,-2.4,0)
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
                UNITY_DEFINE_INSTANCED_PROP(float4, _Tail1)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Tail2)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Tail3)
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
                float3 normal=v.normal;
                // Recover the original SquishyTrail idea: the rear of the supplied sphere
                // becomes the flagellum itself. There is no appended tube or root seam.
                // Preserve the rounded head well behind its widest cross-section;
                // begin the broad tail shoulder at the original rear third.
                float q=saturate((-.18-v.pos.z)/.32);
                if(q>0)
                {
                    float u=pow(q,1.65), w=1-u;
                    float3 a=float3(0,0,-.18);
                    float3 b=UNITY_ACCESS_INSTANCED_PROP(Jelly,_Tail1).xyz;
                    float3 c=UNITY_ACCESS_INSTANCED_PROP(Jelly,_Tail2).xyz;
                    float3 d=UNITY_ACCESS_INSTANCED_PROP(Jelly,_Tail3).xyz;
                    float3 center=w*w*w*a+3*w*w*u*b+3*w*u*u*c+u*u*u*d;
                    float3 tangent=SafeNormalize(3*w*w*(b-a)+6*w*u*(c-b)+3*u*u*(d-c)+float3(0,0,-.001));
                    float3 side=SafeNormalize(float3(-tangent.z,0,tangent.x));
                    // Broad root, smooth concave taper and a travelling wave increasing
                    // toward the tip. The root remains the full body cross-section.
                    float taper=pow(max(.001,1-q),.60);
                    float wave=(sin(u*9-t*1.8)*(.028+speed*.065)+sin(u*15-t*1.2)*.018)*u*u;
                    p=center+side*(p.x*taper+wave)+float3(0,p.y*taper,0);
                    normal=SafeNormalize(side*v.normal.x+float3(0,v.normal.y,0)-tangent*v.normal.z);
                }
                o.world=TransformObjectToWorld(p); o.pos=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(normal); o.local=v.pos.xyz; return o;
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
