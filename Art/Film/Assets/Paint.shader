// Paint takes the light of the scene like the game's own surfaces. While it is wet it is darker and mirrors
// the sky and the lamps, in one smooth sheet that belongs to the paint and fades as it dries.
Shader "Drip/Paint" {
 Properties {
  _MainTex ("Dot", 2D) = "white" {}
  _Glow ("Ignores the light", Float) = 0
  _Now ("Game time", Float) = 0
 }
 SubShader {
  Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
  Pass {
   Tags { "LightMode"="UniversalForward" }
   Blend SrcAlpha OneMinusSrcAlpha
   Cull Off ZWrite Off
   HLSLPROGRAM
   #pragma target 3.5
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
   #pragma multi_compile _ _ADDITIONAL_LIGHTS
   #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
   #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
   #pragma multi_compile_fragment _ _LIGHT_COOKIES
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
   CBUFFER_START(UnityPerMaterial)
    float _Glow, _Now;
   CBUFFER_END
   struct A { float3 pos:POSITION; float3 normal:NORMAL; float4 ink:COLOR; float2 uv:TEXCOORD0; float2 born:TEXCOORD1; };
   struct V { float4 pos:SV_POSITION; float4 ink:COLOR; float3 uv:TEXCOORD0; float3 world:TEXCOORD1;
              float3 normal:TEXCOORD2; float2 plane:TEXCOORD3; float3 across:TEXCOORD4; float3 up:TEXCOORD5; };
   V vert(A v) {
     V o;
     o.world=TransformObjectToWorld(v.pos);
     o.pos=TransformWorldToHClip(o.world);
     o.normal=TransformObjectToWorldNormal(v.normal);
     o.ink=v.ink;
     o.uv=float3(v.uv,v.born.x);
     float4x4 m=GetObjectToWorldMatrix();
     float3 x=m._m00_m10_m20, y=m._m01_m11_m21, z=m._m02_m12_m22;
     float3 local=v.pos*float3(length(x),length(y),length(z));
     x=normalize(x); y=normalize(y); z=normalize(z);
     float3 an=abs(v.normal);
     // The waves lie in two axes of the object. Their world directions turn the slopes the right way.
     if(an.y>max(an.x,an.z)) { o.plane=local.xz; o.across=x; o.up=z; }
     else if(an.x>an.z) { o.plane=local.zy; o.across=z; o.up=y; }
     else { o.plane=local.xy; o.across=x; o.up=y; }
     return o;
   }
   // How far the paint leans in both axes. Every mark lies on the wall like a flat drop, and marks in a row blend
   // into one rounded line. Slow waves keep the light on it from looking drawn with a ruler.
   float2 lean(float2 uv,float2 p) {
     float2 d=uv*2-1, ux=ddx(uv), uy=ddy(uv), px=ddx(p), py=ddy(p);
     float turn=ux.x*uy.y-ux.y*uy.x;
     float2 to=px*(d.x*uy.y-d.y*uy.x)+py*(d.y*ux.x-d.x*ux.y);
     to*=sign(turn);
     return to/max(length(to),1e-9)*min(length(d),1)
       +.16*float2(cos(p.x*25+2*sin(p.y*16)),cos(p.y*29+2.2*sin(p.x*13+2)));
   }
   float3 mirror(Light light,float3 n,float3 v) {
     float h=saturate(dot(n,normalize(v+light.direction)));
     float lit=smoothstep(0,.2,dot(n,light.direction))*light.distanceAttenuation*light.shadowAttenuation;
     return min(light.color*lit,2)*(.22*pow(h,28)+.75*pow(h,260));
   }
   half4 frag(V i):SV_Target {
     float4 ink=i.ink*SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv.xy);
     InputData at=(InputData)0;
     at.positionWS=i.world;
     at.normalWS=normalize(i.normal);
     at.viewDirectionWS=GetWorldSpaceNormalizeViewDir(i.world);
     at.shadowCoord=TransformWorldToShadowCoord(i.world);
     at.bakedGI=SampleSH(at.normalWS);
     at.shadowMask=1;
     float wet=1-smoothstep(1.5,7,_Now-i.uv.z);
     // Wet paint is deeper in color.
     float3 body=ink.rgb*lerp(1,.45+.38*ink.rgb,wet);
     float3 lit=_Glow>.5?body:UniversalFragmentBlinnPhong(at,body,half4(0,0,0,1),0,0,1,half3(0,0,1)).rgb;
     float2 slope=lean(i.uv.xy,i.plane);
     UNITY_BRANCH if(wet>.002) {
       float3 v=at.viewDirectionWS, n=at.normalWS;
       if(dot(n,v)<0) n=-n;
       float2 w=slope*.12;
       float3 bent=normalize(n+i.across*w.x+i.up*w.y);
       float3 flat=reflect(-v,n), r=reflect(-v,bent);
       // Up along the surface. On a floor that is away from the eye.
       float3 rise=float3(0,1,0)-n*n.y;
       rise=normalize(rise+(n*dot(v,n)-v)*(1.001-length(rise)));
       // The rounded side catches the light of the sky wherever the eye is. A floor would mirror nothing but sky otherwise.
       float tilt=dot(r-flat,rise)+clamp(flat.y*.3,-.06,.05);
       n=bent;
       // The probes keep their daylight at night, so they give only the shapes and the ambient light the brightness.
       float3 seen=DecodeHDREnvironment(SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0,samplerunity_SpecCube0,r,2.5),unity_SpecCube0_HDR);
       float3 mean=DecodeHDREnvironment(SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0,samplerunity_SpecCube0,float3(0,1,0),6),unity_SpecCube0_HDR);
       float shape=clamp(Luminance(seen)/max(Luminance(mean),.02),.5,1.6);
       float3 sky=max(SampleSH(float3(0,1,0)),0)*shape*(.08+1.7*smoothstep(.05,.11,tilt)*(1-smoothstep(.15,.23,tilt)));
       lit*=1+wet*clamp(tilt*1.6,-.35,.1);
       float edge=1-saturate(dot(n,v));
       float share=min(.2+.8*edge*edge*edge*edge*edge,.55);
       float3 shine=sky*share*1.7;
       shine+=mirror(GetMainLight(at.shadowCoord,i.world,1),n,v);
       uint count=GetAdditionalLightsCount();
       for(uint k=0;k<count;k++) shine+=mirror(GetAdditionalLight(k,i.world),n,v);
       // The shine takes on some of the paint's color.
       float3 tint=ink.rgb/max(max(ink.r,max(ink.g,ink.b)),.05);
       lit+=shine*lerp(1,tint,.55)*wet;
     }
     return half4(lit,ink.a);
   }
   ENDHLSL
  }
 }
}
