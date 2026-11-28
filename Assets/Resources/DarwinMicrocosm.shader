Shader "Darwin/LivingMicroscope"
{
    Properties
    {
        _CellAtlas ("Original packed cell shapes", 2D) = "black" {}
        _FlowNoise ("Periodic flow field", 2D) = "gray" {}
        _DeepColor ("Water", Color) = (.008,.018,.026,1)
        _MembraneColor ("Membranes", Color) = (.12,.59,.48,1)
        _OrganismColor ("Microfauna", Color) = (.56,.74,.38,1)
        _Span ("Field span", Vector) = (30,30,1,0)
        _FarOrigin ("Deep parallax", Vector) = (0,0,0,0)
        _NearOrigin ("Tissue parallax", Vector) = (0,0,0,0)
        _LifeOrigin ("Swimmer/mote parallax", Vector) = (0,0,0,0)
        _Motion ("Clock / phase / activity / cycle", Vector) = (0,0,.3,0)
        _Current ("Current direction / age / active", Vector) = (1,0,0,0)
        _CurrentAdvection ("Integrated current harmonics", Vector) = (0,0,0,0)
        _CurrentPhase ("Lane phase / final harmonic", Vector) = (0,1,0,0)
        _WorldFrame ("Camera world XZ / magnification / seed", Vector) = (0,0,1,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Background+500" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Microscope"
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite On ZTest LEqual Cull Off Blend Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_CellAtlas); SAMPLER(sampler_CellAtlas);
            TEXTURE2D(_FlowNoise); SAMPLER(sampler_FlowNoise);
            CBUFFER_START(UnityPerMaterial)
                half4 _DeepColor, _MembraneColor, _OrganismColor;
                float4 _Span, _FarOrigin, _NearOrigin, _LifeOrigin, _Motion, _Current, _WorldFrame, _CurrentAdvection, _CurrentPhase;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float2 screen : TEXCOORD1; };
            V vert(A v)
            {
                V o; o.positionCS=TransformObjectToHClip(v.positionOS.xyz);
                o.uv=(v.uv-.5)*_Span.xy;
                o.screen=o.positionCS.xy/o.positionCS.w;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                float t=_Motion.x, phase=_Motion.y;
                float2 p=i.uv;
                // Two tiny periodic flow fields replace runtime FBM/cellular searches.
                half3 flow=SAMPLE_TEXTURE2D(_FlowNoise,sampler_FlowNoise,p*.018+float2(t*.007,-t*.004)).rgb;
                half2 counter=SAMPLE_TEXTURE2D(_FlowNoise,sampler_FlowNoise,p*.026+float2(-t*.003,t*.006)+.43).gr;
                float2 warp=(flow.rg-.5)*.10+(counter-.5)*.035;
                float2 wave=sin(p.yx*.21+float2(t*.37+phase,-t*.29-phase))*.006;
                float2 farUV=p*.021+_FarOrigin.xy+float2(t*.0014,-t*.0008)+warp*.48;
                half2 farCell=SAMPLE_TEXTURE2D_LOD(_CellAtlas,sampler_CellAtlas,farUV,1.5).rg;
                float2 nearUV=p*.035+_NearOrigin.xy+float2(-t*.0018,t*.0012)+warp+wave;
                half2 nearCell=SAMPLE_TEXTURE2D(_CellAtlas,sampler_CellAtlas,nearUV).rg;
                // The organisms drift across tissue instead of being painted on a common plane.
                float2 swimUV=p*.042+_LifeOrigin.xy+float2(t*.004,-t*.003)+warp*.6+wave*1.7;
                half swimmer=SAMPLE_TEXTURE2D(_CellAtlas,sampler_CellAtlas,swimUV).b;
                float2 moteUV=p*.058+_LifeOrigin.zw+float2(-t*.006,t*.0025)+(counter-.5)*.027;
                // Reconstruct the same world-space broad lanes used by CurrentAt().
                // The closed-form tide integral avoids reversing particle motion when
                // the current accelerates/decelerates over a long generation.
                float2 world=_WorldFrame.xy+p*_WorldFrame.z;
                float crossLane=dot(world,float2(-_Current.y,_Current.x));
                float sa,ca; sincos(crossLane*.34,sa,ca);
                float laneSine=sa*_CurrentPhase.y+ca*_CurrentPhase.x;
                half lane=.5h+.6h*laneSine-.2h*laneSine*laneSine*laneSine;
                float sin3=sa*(3-4*sa*sa), cos3=ca*(4*ca*ca-3);
                float distance=_CurrentAdvection.x+_CurrentAdvection.y*sa+_CurrentAdvection.z*ca+_CurrentAdvection.w*sin3+_CurrentPhase.z*cos3;
                float advected=dot(world,_Current.xy)-distance;
                float2 currentMoteUV=float2(advected*.027,crossLane*.065)/_WorldFrame.z+_WorldFrame.ww+float2(.173,.627);
                moteUV=lerp(moteUV,currentMoteUV,_Current.w);
                half mote=SAMPLE_TEXTURE2D(_CellAtlas,sampler_CellAtlas,moteUV).a;
                half pulse=.88h+.12h*sin(t*.83+phase+flow.b*5);
                half shimmer=.78h+.22h*sin(t*1.3+phase+counter.x*7);
                half cloud=flow.b*.25h+counter.x*.4h;
                half3 color=_DeepColor.rgb+_MembraneColor.rgb*cloud*.025h;
                color+=_MembraneColor.rgb*(farCell.r*.075h+farCell.g*.043h)*pulse;
                // A broad defocused halo and a finer membrane provide optical depth without blur passes.
                color+=lerp(_MembraneColor.rgb,_OrganismColor.rgb,.14h)*(nearCell.r*.155h+nearCell.g*.078h)*shimmer;
                color+=_OrganismColor.rgb*swimmer*(.17h+_Motion.z*.055h)*pulse;
                color+=half3(.45,.69,.64)*mote*.29h*shimmer;
                color+=_MembraneColor.rgb*lane*lane*.036h*_Current.w;
                // Microscope illumination is brightest in the field centre. Gentle vignetting
                // preserves the small bright silhouettes while keeping the environment readable.
                half lens=saturate(1-dot(i.screen*half2(.62,.47),i.screen*half2(.62,.47)));
                color*=.64h+lens*.36h;
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
