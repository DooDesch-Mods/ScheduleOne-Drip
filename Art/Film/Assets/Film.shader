Shader "Drip/Water film" {
 SubShader {
  Tags { "Queue"="Transparent-5" "RenderType"="Transparent" }
  Pass {
   Blend One OneMinusSrcAlpha
   Cull Off ZWrite Off
   CGPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   float _Now;
   float4 _Pad;
   struct V { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1;
              float3 spot:TEXCOORD2; float2 plane:TEXCOORD3; };
   V vert(appdata_full v) {
     V o;
     o.pos=UnityObjectToClipPos(v.vertex);
     o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
     o.normal=UnityObjectToWorldNormal(v.normal);
     o.spot=float3(v.texcoord.xy*2-1,v.texcoord1.x);
     float3 local=v.vertex.xyz*float3(length(unity_ObjectToWorld._m00_m10_m20),length(unity_ObjectToWorld._m01_m11_m21),length(unity_ObjectToWorld._m02_m12_m22));
     float3 an=abs(v.normal);
     o.plane=an.y>max(an.x,an.z)?local.xz:(an.x>an.z?local.zy:local.xy);
     return o;
   }
   float hash(float2 p) {
     float3 a=frac(p.xyx*float3(.1031,.1030,.0973));
     a+=dot(a,a.yzx+33.33);
     return frac((a.x+a.y)*a.z);
   }
   float noise(float2 p) {
     float2 a=floor(p), f=frac(p);
     f=f*f*(3-2*f);
     return lerp(lerp(hash(a),hash(a+float2(1,0)),f.x),
                 lerp(hash(a+float2(0,1)),hash(a+1),f.x),f.y)*2-1;
   }
   // A small clear droplet with a lit meniscus, weighted down as it evaporates.
   float drop(float2 uv,float wet,float2 shine) {
     float2 cell=floor(uv);
     float seed=hash(cell);
     float2 a=frac(uv)-.2-.6*float2(hash(cell+17),hash(cell-9));
     float radius=(.055+.135*hash(cell-31))*wet;
     float d=length(a);
     float aa=max(.012,fwidth(d));
     float disc=1-smoothstep(radius-aa,radius+aa,d);
     float rim=smoothstep(radius*.55,radius+aa,d);
     float spec=1-smoothstep(.0,.44*radius+aa,length(a-shine*radius));
     return disc*(.12*rim+spec)*smoothstep(.68,.94,seed)*saturate(1-aa*2.7);
   }
   float4 frag(V i):SV_Target {
     float3 n=normalize(i.normal);
     float2 q=i.plane;
     float cloud=noise(q*9);
     float fine=noise(q*52+cloud);
     float age=max(0,_Now-i.spot.z);
     float wet=1-smoothstep(1,20,age);
     float d=length(i.spot.xy)+.045*cloud+.022*fine+.10*(1-wet);
     float mask=(1-smoothstep(.66,1,d))*wet;
     clip(mask-.002);
     float3 v=normalize(_WorldSpaceCameraPos-i.world);
     float3 r=reflect(-v,n);
     float3 env=DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0,r,2.1),unity_SpecCube0_HDR);
     float grazing=pow(1-saturate(dot(n,v)),2.5);
     float sky=smoothstep(.04,.31,r.y+.035*cloud);
     float band=r.y+.14*r.x-.12*r.z+.013*cloud+.003*fine;
     float window=exp2(-95*(band-.16)*(band-.16))+.65*exp2(-210*(band-.76)*(band-.76));
     float2 shine=float2(-.33,.38)+.18*r.xy;
     float beads=drop(q*17,wet,shine)+.37*drop(q*36+.5,wet,shine);
     float soft=mask*(.065+.032*grazing);
     float3 sheen=.20*min(env,1.5)+float3(.75,.91,1)*(.042+.03*sky+.23*window+.012*cloud+.27*grazing);
     float foam=saturate(1-age/1.02)*smoothstep(.19,.95,fine+.27*cloud);
     float shade=_Pad.w*(1-smoothstep(.068,.146,length(i.world-_Pad.xyz)));
     return float4((sheen*soft+mask*(beads*.083+foam*.065)*float3(.87,.97,1))*(1-shade),
       soft+mask*(foam*.07+shade*.23));
   }
   ENDCG
  }
 }
}
