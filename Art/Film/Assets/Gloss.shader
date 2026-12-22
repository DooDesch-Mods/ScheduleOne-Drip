// The highlights on fresh paint. Films overlap, so the brightest one wins instead of adding up, and the
// pattern follows the surface instead of the single film.
Shader "Drip/Wet paint" {
 SubShader {
  Tags { "Queue"="Transparent+1" "RenderType"="Transparent" }
  Pass {
   BlendOp Max
   Blend One One
   Cull Off ZWrite Off
   CGPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   float _Now;
   // Set by the game's render pipeline.
   float4 _MainLightPosition, _MainLightColor;
   struct V { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1;
              float3 spot:TEXCOORD2; float2 plane:TEXCOORD3;
              float3 across:TEXCOORD4; float3 up:TEXCOORD5; };
   V vert(appdata_full v) {
     V o;
     o.pos=UnityObjectToClipPos(v.vertex);
     o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
     o.normal=UnityObjectToWorldNormal(v.normal);
     o.spot=float3(v.texcoord.xy*2-1,v.texcoord1.x);
     float3 local=v.vertex.xyz*float3(length(unity_ObjectToWorld._m00_m10_m20),length(unity_ObjectToWorld._m01_m11_m21),length(unity_ObjectToWorld._m02_m12_m22));
     float3 an=abs(v.normal);
     float3 x=normalize(unity_ObjectToWorld._m00_m10_m20), y=normalize(unity_ObjectToWorld._m01_m11_m21), z=normalize(unity_ObjectToWorld._m02_m12_m22);
     // The pattern lies in two axes of the object. Their world directions turn its slopes the right way.
     if(an.y>max(an.x,an.z)) { o.plane=local.xz; o.across=x; o.up=z; }
     else if(an.x>an.z) { o.plane=local.zy; o.across=z; o.up=y; }
     else { o.plane=local.xy; o.across=x; o.up=y; }
     return o;
   }
   float hash(float2 p) {
     float3 a=frac(p.xyx*float3(.1031,.1030,.0973));
     a+=dot(a,a.yzx+33.33);
     return frac((a.x+a.y)*a.z);
   }
   float noise(float2 p) {
     float2 a=floor(p), f=frac(p);
     f=f*f*f*(f*(f*6-15)+10);
     return lerp(lerp(hash(a),hash(a+float2(1,0)),f.x),
                 lerp(hash(a+float2(0,1)),hash(a+1),f.x),f.y)*2-1;
   }
   // Fresh paint lies in small rounded bumps.
   float height(float2 p) {
     float2 a=float2(.8*p.x+.6*p.y,.8*p.y-.6*p.x), b=float2(.28*p.x-.96*p.y,.96*p.x+.28*p.y);
     return noise(a*42)+.25*noise(b*90+5);
   }
   float4 frag(V i):SV_Target {
     float age=max(0,_Now-i.spot.z);
     float wet=1-smoothstep(1.5,7,age);
     float d=length(i.spot.xy)+.5*(1-wet)+.12*noise(i.plane*60);
     float mask=(1-smoothstep(.6,1,d))*wet;
     clip(mask-.004);
     float3 n=normalize(i.normal);
     float3 v=normalize(_WorldSpaceCameraPos-i.world);
     if(dot(n,v)<0) n=-n;
     float h=height(i.plane);
     float2 slope=float2(height(i.plane+float2(.002,0))-h,height(i.plane+float2(0,.002))-h);
     float3 bent=normalize(n-(i.across*slope.x+i.up*slope.y)*.62);
     // Only what the bumps add to the reflection of the flat surface shines, or a floor would mirror the whole sky.
     float3 lift=reflect(-v,bent)-reflect(-v,n);
     float3 rise=float3(0,1,0)-n*n.y;
     rise=normalize(rise+(n*dot(v,n)-v)*(1.001-length(rise)));
     // The reflection probes keep their daylight at night, the ambient light does not.
     float3 sky=min(max(ShadeSH9(float4(0,1,0,1)),0),1);
     sky*=1.15*dot(sky,float3(.3,.6,.1));
     // A wide soft reflection with a bright core.
     float band=dot(lift,rise)+.12*dot(lift,cross(rise,n));
     float window=.8*pow(smoothstep(.02,.36,band),1.5)+.7*smoothstep(.3,.45,band);
     float sun=pow(saturate(dot(bent,normalize(v+_MainLightPosition.xyz))),70);
     float3 shine=sky*window+min(_MainLightColor.rgb,1)*sun*.12;
     return float4(min(shine,1.2)*mask,0);
   }
   ENDCG
  }
 }
}
