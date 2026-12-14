Shader "ColonyCrew/HDSkyBody"
{
    // The gas giant in the sky: lit by the sun, with an atmosphere rim; drawn after the sky, never fogged.
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _Rim ("Rim", Color) = (0.4,0.8,1,1)
        _LightDir ("Light Dir", Vector) = (0.3,0.6,0.5,0)
        _Brightness ("Brightness", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent-400" }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode"="ForwardOnly" }
            Blend One Zero
            ZWrite Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST; float4 _Color; float4 _Rim; float4 _LightDir; float _Brightness;
            CBUFFER_END
            struct A { float3 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 n : TEXCOORD1; float3 w : TEXCOORD2; };
            V vert (A i)
            {
                V o; float3 w = TransformObjectToWorld(i.pos);
                o.pos = TransformWorldToHClip(w); o.uv = TRANSFORM_TEX(i.uv, _MainTex);
                o.n = TransformObjectToWorldNormal(i.n); o.w = w; return o;
            }
            float4 frag (V i) : SV_Target
            {
                float3 n = normalize(i.n); float3 v = normalize(-i.w); // world is camera-relative in HDRP
                float l = saturate(dot(n, normalize(_LightDir.xyz)) * 0.8 + 0.2);
                float rim = pow(1 - saturate(dot(n, v)), 3);
                float3 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb * _Color.rgb * l + _Rim.rgb * rim;
                return float4(c * _Brightness, 1);
            }
            ENDHLSL
        }
    }
}
