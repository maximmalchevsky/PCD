Shader "Construction/DieselCycle"
{
    Properties { _Cycle ("Crank degrees, combustion, clearance, injector only", Vector) = (0,1,.005,0) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Cycle;
            CBUFFER_END

            struct Output { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };
            Output Vert(float3 p : POSITION, float2 uv : TEXCOORD0)
            {
                // Only the gas column follows the piston. The nozzle stays in the head.
                if (uv.y > 0) p.y = -_Cycle.z;
                Output o;
                o.position = TransformObjectToHClip(p);
                o.uv = uv;
                return o;
            }

            float Hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031,.1030,.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(Hash(i),Hash(i+float2(1,0)),f.x),
                            lerp(Hash(i+float2(0,1)),Hash(i+1),f.x), f.y);
            }
            float Cloud(float2 p)
            {
                float a = Noise(p);
                float b = Noise(p*2.7 + 1.5*a);
                return .5*a + .32*b + .18*Noise(p*6.2 + 2*b);
            }
            float Specks(float2 p)
            {
                float2 d = frac(p)-.5 + .55*(float2(Hash(floor(p)),Hash(floor(p)+3))-.5);
                return 1-smoothstep(.045,.22,length(d));
            }

            // Longitudinal section of the injector. The needle lifts away from its seat.
            half4 Injector(float2 uv, float t, float open)
            {
                float x = abs(uv.x), y = -uv.y;
                float width = .43 + .32*smoothstep(.04,.18,y) + .25*step(.28,y);
                clip(width-x);
                float r = x/width;
                float groove = step(.28,y)*step(y,.325) + step(.84,y)*step(y,.89);
                float3 steel = lerp(float3(.12,.17,.22),float3(.78,.87,.96),1-r);
                steel += .46*exp(-140*pow(abs(r-.75),2));
                steel *= 1-.7*groove;
                float port = .12+.43*smoothstep(.03,.24,y);
                float pin = .28*smoothstep(.025,.19,y-.095*open);
                float flow = .4+.6*pow(abs(cos(y*16 + t*.18)),6);
                if (x<port) steel = float3(.64,.29,.04)*(.34+open*flow*1.6);
                if (x<pin) steel = lerp(float3(.17,.22,.28),float3(.91,.97,1),x/.28);
                return half4(steel,1);
            }

            half4 Frag(Output input) : SV_Target
            {
                float a = _Cycle.x;
                // Signed angle around firing TDC keeps spray and noise continuous over 720 degrees.
                float t = a > 540 ? a-720 : a;
                float powered = _Cycle.y;
                float open = powered*smoothstep(-22,-17,t)*(1-smoothstep(9,14,t));
                if (input.uv.y < 0) return Injector(input.uv, t, open);

                float2 p = input.uv;
                float x = p.x, y = p.y;
                float u = abs(x);
                float side = 1-smoothstep(.89,1,u);
                float height = _Cycle.z/.039;
                float k = a*.008726646;
                float2 wind = float2(sin(k),cos(k));
                float2 q = float2(x*3.1,y*height*3.1);
                float swirl = Cloud(q + wind*3 + float2(sin(4*y+k),cos(3*x-k)));
                // Fresh air is optically clear. Only show motion near the open valve.
                float compression = smoothstep(570,715,a);
                float exhaust = powered*(1-smoothstep(275,370,a));
                float heat = powered*(compression + exhaust*(1-smoothstep(35,200,a)));
                float3 rgb = lerp(float3(.51,.48,.44),float3(1,.31,.05),heat);
                float opacity = side * (exhaust*(.025+.15*swirl) + heat*.20);

                // Filaments through the valve curtain change direction with the stroke.
                float intake = saturate(1-abs(a-450)/100);
                float outflow = saturate(1-abs(a-270)/100);
                float flow = max(intake,outflow);
                if (flow>0)
                {
                    float signX = intake>0 ? -1 : 1;
                    float lane = x*signX - .54 + .74*y*y + .13*sin(6*y);
                    float stream = lane/(.17+.28*y);
                    float along = 6*y + signX*a*.028;
                    float bands = pow(abs(cos(stream*6)),12)*smoothstep(.2,.8,frac(along+.3*stream));
                    float curtain = flow*exp(-stream*stream)*(1-smoothstep(.42,1,y));
                    float air = .06 + .44*bands + .22*Specks(float2(stream*4,along*2));
                    rgb = lerp(rgb,float3(.87,.86,.82),curtain);
                    opacity += curtain*air;
                }
                // Multi-hole atomisation. Each jet has a moving tip, liquid core and dispersed edge.
                float spray = 0;
                if (powered>0 && t>-21 && t<25)
                {
                    float2 jet = float2(u,y);
                    if (_Cycle.w>.5) jet = float2(u*.91,y*.96);
                    float dist = length(jet);
                    float spread = _Cycle.w>.5 ? .68 : 1.0;
                    float tip = smoothstep(-21,-7,t)*1.23;
                    float travel = (1-smoothstep(tip,tip+.22,dist))*smoothstep(-.4,.05,dist-(t-11)*.116);
                    float2 cells = float2((dist-.063*t)*37,x*56 + 8*y);
                    float drops = Specks(cells);
                    float mist = Noise(cells*.32);
                    float width = .014 + (.063+.09*mist)*dist;
                    float d = min(abs(jet.x-jet.y*spread*.31),abs(jet.x-jet.y*spread*.82));
                    d = min(d,abs(jet.x-jet.y*spread*1.63)*.7);
                    float cone = exp(-d*d/(width*width));
                    spray = travel*(cone*(.27+.68*mist+.67*drops) + .64*drops*exp(-d/width));
                    rgb = lerp(rgb,float3(1,.79,.42)+.45*drops+.12*cone,saturate(spray));
                    opacity += spray;
                }
                if (_Cycle.w>.5) return half4(rgb,saturate(spray));

                // Ignition kernels spread out from both jets, then burn out into cooler exhaust.
                if (powered>0 && t>=-3 && t<154)
                {
                    float2 flameUV = float2(5*x,3*y);
                    float eddy = Cloud(flameUV + float2(.055*t,-.086*t)+swirl);
                    float front = length(float2((u-.34)*.82, (y-.54)*.59));
                    float time = t+3;
                    float burn = smoothstep(-.12,.12,.064*time - front + .42*(eddy-.5));
                    burn *= 1-smoothstep(46,153,t+56*(.5-eddy));
                    float core = saturate(eddy*1.75 + .30 - t*.010 - front*.63);
                    float3 fire = lerp(float3(.81,.057,.003),float3(1.7,.45,.013),smoothstep(.06,.68,core));
                    fire = lerp(fire,float3(2.2,1.6,.69),smoothstep(.62,1,core));
                    float flash = exp(-.014*(t-4)*(t-4));
                    float streak = exp(-42*abs(y-.53+.10*sin(x*12)));
                    fire += flash*(streak + 1.3*exp(-35*front*front))*float3(1.7,1.3,1.2);
                    rgb = lerp(rgb,fire,burn*(1-.38*saturate(spray)));
                    opacity = max(opacity,burn);
                }
                return half4(rgb,saturate(opacity)*(.26+.74*side));
            }
            ENDHLSL
        }
    }
}
