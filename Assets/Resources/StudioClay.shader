Shader "Hamware/StudioClay"
{
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct v2f { float4 pos:SV_POSITION; float3 n:TEXCOORD0; float3 world:TEXCOORD1; float3 tint:COLOR; };
            v2f vert(float4 pos:POSITION, float3 normal:NORMAL, float4 color:COLOR)
            {
                v2f v;
                v.pos=UnityObjectToClipPos(pos);
                v.n=UnityObjectToWorldNormal(normal);
                v.world=mul(unity_ObjectToWorld,pos).xyz;
                v.tint=color.rgb;
                return v;
            }
            float4 frag(v2f v):SV_Target
            {
                float3 n=normalize(v.n);
                float key=saturate(dot(n,normalize(float3(-.55,.79,-.36)))*.5+.5);
                float rim=pow(1-saturate(dot(n,float3(0,.39,-.92))),3);
                float warmth=saturate(.46-.09*v.world.x+.13*v.world.y);
                float3 c=v.tint*lerp(float3(.57,.48,.51),float3(1.12,1.09,1.02),key);
                c+=float3(.07,.05,.018)*warmth*(rim+key*.45);
                c+=rim*.07;
                float3 p=v.world-float3(0,0,5000);
                // 机の下、壁際、天板上の柔らかな接地影。
                float2 local=float2(abs(p.x)-2.14,p.z);
                float under=1-smoothstep(.6,2.4,length(local+float2(0,.6)));
                c*=1-.27*under*(1-smoothstep(.13,.92,p.y));
                c*=1-.17*smoothstep(2.3,3.6,p.z)*(1-smoothstep(.0,1.4,p.y));
                float desk=1-smoothstep(.02,.14,abs(p.y-1.266));
                c*=1-.22*desk*(1-smoothstep(.12,1.16,length(local+float2(0,.5))));
                c+=.08*pow(key,8)*float3(1,.84,.6);
                c*=1-.08*smoothstep(3.6,5.4,abs(p.x));
                #ifndef UNITY_COLORSPACE_GAMMA
                c=GammaToLinearSpace(saturate(c));
                #endif
                return float4(c,1);
            }
            ENDHLSL
        }
    }
}
