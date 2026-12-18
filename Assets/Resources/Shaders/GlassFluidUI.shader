// 玻璃流体 UI 着色器：用于屏幕字母与虚拟键盘按键
//   - 取字体/精灵 alpha 的边缘梯度做"玻璃描边"高光
//   - 用可平铺的流体噪声（_FluidTex）在世界坐标里流动取样，形成液态折射的色彩与焦散高光
//   - 顶点色（Image/Text.color）作为染色与透明度来源：打对=绿、打错=红、未打=冷白、按键点亮=青
Shader "Cockpit/GlassFluidUI"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _FluidTex ("Fluid Noise", 2D) = "gray" {}
        _FluidScale ("Fluid Scale", Float) = 0.0045
        _FluidSpeed ("Fluid Speed", Float) = 0.11
        _EdgeWidth ("Edge Width (UV)", Float) = 0.0016
        _RimPower ("Rim Power", Float) = 1.9
        _BodyAlpha ("Body Alpha", Range(0,1)) = 0.62
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float3 wpos : TEXCOORD1;
            };

            sampler2D _MainTex;
            sampler2D _FluidTex;
            fixed4 _Color;
            float _FluidScale;
            float _FluidSpeed;
            float _EdgeWidth;
            float _RimPower;
            float _BodyAlpha;

            v2f vert (appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = v.texcoord;
                o.color = v.color * _Color;
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, i.texcoord);
                float a = tex.a * i.color.a;
                if (a <= 0.001) discard;

                // 1) 边缘 alpha 梯度 → 玻璃描边高光
                float2 tx = float2(_EdgeWidth, _EdgeWidth);
                float ax = tex2D(_MainTex, i.texcoord + float2(tx.x, 0.0)).a - tex2D(_MainTex, i.texcoord - float2(tx.x, 0.0)).a;
                float ay = tex2D(_MainTex, i.texcoord + float2(0.0, tx.y)).a - tex2D(_MainTex, i.texcoord - float2(0.0, tx.y)).a;
                float rim = saturate(sqrt(ax * ax + ay * ay) * _RimPower);

                // 2) 流动液体噪声（世界坐标取样，图案不随字母旋转）
                float2 fp = i.wpos.xy * _FluidScale;
                float t = _Time.y * _FluidSpeed;
                float3 f1 = tex2D(_FluidTex, fp + float2(t, t * 0.6)).rgb;
                float3 f2 = tex2D(_FluidTex, fp * 1.9 + f1.rg * 0.35 - float2(t * 0.7, t * 0.3)).rgb;
                float3 fl = saturate(f1 * 0.62 + f2 * 0.58);

                // 3) 玻璃体色：冷青 → 紫罗兰 → 暖白高光，叠加焦散
                float3 body = lerp(float3(0.55, 0.88, 1.0), float3(0.82, 0.62, 1.0), fl.r);
                body = lerp(body, float3(1.0, 0.97, 0.90), saturate(fl.b * 1.25 - 0.28) * 0.60);
                float caustic = pow(saturate(fl.g * 1.4 - 0.40), 2.4);
                float3 col = body * (0.82 + 0.42 * fl.g) + caustic * float3(1.0, 0.99, 0.94) * 1.05;
                col += pow(saturate(fl.r), 2.0) * float3(0.55, 0.82, 1.0) * 0.35;
                col = lerp(col, float3(1.0, 1.0, 1.0), rim * 0.90);
                col *= i.color.rgb;

                float alpha = saturate(a * (_BodyAlpha + (1.0 - _BodyAlpha) * saturate(fl.b * 0.75 + rim)));
                return fixed4(col, alpha);
            }
            ENDCG
        }
    }
}
