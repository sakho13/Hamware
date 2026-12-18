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
                float3 c=v.tint*lerp(float3(.59,.55,.61),float3(1.11,1.06,.97),key);
                float3 p=v.world-float3(0,0,5000);
                float2 local=float2(abs(p.x)-2.8,p.z+1.15);
                float floorMask=1-smoothstep(.13,.88,p.y);
                float under=1-smoothstep(.55,1.7,length(local*float2(.8,1.28)));
                c*=1-.24*under*floorMask;
                c*=1-.19*max(smoothstep(2.55,4,p.z),smoothstep(5.45,7,-p.x))*floorMask;
                // 窓から差し込む朝日。窓枠の影を床板の上に落とす。
                float pane=p.x+.52*p.z;
                float sun=(1-smoothstep(2.55,2.71,abs(pane+1.8)))*smoothstep(-3.2,-2.8,p.z);
                sun*=smoothstep(.03,.12,abs(frac((pane+1.8)/1.78+.5)-.5));
                c+=float3(.105,.084,.046)*sun*floorMask;
                c+=.045*pow(key,8)*float3(1,.84,.6);
                #ifndef UNITY_COLORSPACE_GAMMA
                c=GammaToLinearSpace(saturate(c));
                #endif
                return float4(c,1);
            }
            ENDHLSL
        }
    }
}
