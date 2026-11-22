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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color; float _Speed, _Gulp, _Phase;
            CBUFFER_END
            struct A { float4 pos : POSITION; float3 normal : NORMAL; };
            struct V { float4 pos : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float3 local : TEXCOORD2; };
            V vert(A v)
            {
                V o; float3 p=v.pos.xyz;
                float t=_Time.y*3.1+_Phase;
                // Less than five percent wobble; the rear can stretch but never invert.
                float ripple=sin(p.x*9+t)*sin(p.z*8-t*.7)*.022;
                p += v.normal*(ripple + sin(p.z*9-t*2)*_Gulp*.018);
                p.z -= (1-smoothstep(-.45,.05,p.z))*_Speed*.12;
                p.x *= 1+sin(t+p.z*7)*.022*_Speed;
                o.world=TransformObjectToWorld(p); o.pos=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(v.normal); o.local=p; return o;
            }
            half4 frag(V i) : SV_Target
            {
                float3 n=normalize(i.normal), view=SafeNormalize(GetCameraPositionWS()-i.world);
                float rim=pow(1-saturate(dot(n,view)),2.1);
                float diffuse=saturate(dot(n,normalize(float3(-.5,1,.35))));
                float3 halfDir=normalize(view+normalize(float3(-.45,1,.45)));
                float gloss=pow(saturate(dot(n,halfDir)),65)*.66;
                float radial=length(i.local.xz-float2(.02,-.12));
                float nucleus=exp(-radial*radial*42)*saturate(n.y)*.55;
                float cells=pow(saturate(sin(i.local.x*37+_Phase)*sin(i.local.z*31-_Phase)),12)*.1;
                half3 base=_Color.rgb*(.28+diffuse*.61);
                base+=_Color.rgb*(rim*.58+nucleus+cells);
                base+=half3(.65,1,.88)*(rim*.16+gloss);
                base=lerp(base,base+half3(.18,.28,.09),_Gulp*.22);
                return half4(base,1);
            }
            ENDHLSL
        }
    }
}
