Shader "Hamware/StudioClay"
{
    Properties
    {
        _Daylight ("Day, elevation, sunset, night", Vector) = (0, .48, 0, 0)
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            float4 _Daylight;
            struct v2f { float4 pos:SV_POSITION; float3 n:TEXCOORD0; float3 world:TEXCOORD1; float4 tint:COLOR; };
            v2f vert(float4 pos:POSITION, float3 normal:NORMAL, float4 color:COLOR)
            {
                v2f v;
                v.pos=UnityObjectToClipPos(pos);
                v.n=UnityObjectToWorldNormal(normal);
                v.world=mul(unity_ObjectToWorld,pos).xyz;
                v.tint=color;
                return v;
            }

            float disc(float2 d, float radius)
            {
                return 1-smoothstep(radius-.018,radius+.018,length(d));
            }

            // 出窓と増築側の空。太陽と月は出窓にだけ描く。
            float3 sky(float3 p)
            {
                float h=saturate((p.y-1.3)/1.75);
                float3 horizon=lerp(float3(1,.95,.77),float3(.8,.97,1),_Daylight.x);
                float3 c=lerp(horizon,float3(.39,.78,.97),h);
                c=lerp(c,lerp(float3(1,.74,.30),float3(.96,.37,.31),h),_Daylight.z);
                if (p.z>3)
                {
                    float2 sun=p.xy-float2(-5.67+4.05*_Daylight.x,2.25+.62*sin(_Daylight.x*3.14159));
                    c+=float3(.36,.21,.07)*exp(-dot(sun,sun)*2.4);
                    c=lerp(c,float3(1,1,.8),disc(sun,.30));
                }
                float3 dark=lerp(float3(.37,.42,.71),float3(.10,.14,.36),h);
                if (p.z>3)
                {
                    float2 moon=p.xy-float2(-5.52,2.42);
                    dark+=float3(.16,.14,.09)*exp(-dot(moon,moon)*2);
                    dark=lerp(dark,float3(1,.95,.72),disc(moon,.34)*(1-disc(moon-float2(.14,.09),.30)));
                    float stars=disc(p.xy-float2(-3.81,2.73),.055)+disc(p.xy-float2(-3.36,2.16),.04)
                        +disc(p.xy-float2(-1.93,2.78),.065)+disc(p.xy-float2(-2.34,2.22),.036);
                    dark+=stars*float3(.85,.87,.75);
                }
                return lerp(c,dark,_Daylight.w);
            }

            // 床から光線を窓の平面までたどり、開口部と桟の位置で光を遮る。
            float windowLight(float3 p, float slope)
            {
                float depth=3.49-p.z;
                float2 atWindow=float2(p.x+3.7-depth*slope,p.y+depth*_Daylight.y);
                float2 edge=abs(atWindow-float2(0,2.03));
                float opening=(1-smoothstep(2.60,2.80,edge.x))*(1-smoothstep(.90,1.07,edge.y));
                float bars=smoothstep(.018,.116,abs(edge.x-.91))*smoothstep(.018,.105,abs(atWindow.y-2.48));
                return opening*bars*saturate(depth*4)*smoothstep(-.08,.01,p.y);
            }

            float3 shade(float3 p, float3 n, float3 tint, float surface)
            {
                float sunset=_Daylight.z, night=_Daylight.w;
                float slope=lerp(-.26,1.16,_Daylight.x);
                float3 incoming=normalize(float3(-slope,_Daylight.y,1));
                float3 keyDir=normalize(lerp(float3(-.5,.86,-.28),incoming,.34+.23*sunset));
                float key=saturate(dot(n,keyDir)*.5+.5);
                float3 c=tint*lerp(float3(.57,.54,.61),float3(1.08,1.05,.98),key);
                // StudioMesh.Surface の区分は頂点色のAに格納する。
                if (surface>3.5) return lerp(c,tint,.7);
                if (surface>2.5) return lerp(c,float3(1,1,.76),saturate(night*1.8));
                if (surface>1.5) return c*lerp(1,float3(.93,.62,.42),sunset)*lerp(1,float3(.23,.32,.54),night);
                if (surface>.5) return sky(p);

                float floorMask=1-smoothstep(.13,.88,p.y);
                float row=p.z < -9.8 ? -11.5 : (p.z < -4.2 ? -5.9 : 0);
                float2 desk=float2(abs(p.x)-2.8,p.z-row+1.1);
                float2 offset=desk+float2(sign(p.x)*slope,-.75)/(_Daylight.y+.35);
                float under=1-smoothstep(.59,1.82,length(desk*float2(.81,1.32)));
                float cast=1-smoothstep(.82,1.67,length(offset*float2(.82,1.32)));
                c*=1-(.21*under+.12*cast*(1-night))*floorMask;
                c*=1-.18*max(smoothstep(2.55,4,p.z),smoothstep(5.45,7,-p.x))*floorMask;
                c+=.04*pow(key,8)*float3(1,.84,.6);
                float3 base=c;
                float sun=windowLight(p,slope)*saturate(n.y+.1)*floorMask;
                c*=lerp(float3(1,.99,.97),float3(1,1.01,1.03),_Daylight.x);
                c*=lerp(1,float3(1.02,.77,.67),sunset);
                c+=lerp(float3(.165,.124,.065),float3(.42,.21,.045),sunset)*sun*(1-.55*under);

                // 各机に暖色の明かりを落とし、顔と手元を読める明るさに保つ。
                float2 lamp=desk+float2(1.21,.5);
                float pool=exp(-.24*dot(lamp,lamp));
                float work=exp(-.22*dot(desk,desk));
                float3 lit=base*float3(.43,.52,.76);
                lit+=base*float3(.54,.34,.11)*work+float3(.23,.125,.035)*pool*saturate(.5+n.y);
                lit+=float3(.065,.042,.019)*pool;
                return lerp(c,lit,night);
            }

            float4 frag(v2f v):SV_Target
            {
                float3 p=v.world-float3(0,0,5000);
                float3 c=shade(p,normalize(v.n),v.tint.rgb,v.tint.a*255);
                #ifndef UNITY_COLORSPACE_GAMMA
                c=GammaToLinearSpace(saturate(c));
                #endif
                return float4(c,1);
            }
            ENDHLSL
        }
    }
}
