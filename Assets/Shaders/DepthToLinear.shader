// Unity Replacement Shader: 直接渲染场景物体的线性深度（米）
// 用于 Pepper 视觉 SLAM 的深度图像生成
// 使用方式：通过 Camera.RenderWithShader(shader, "") 替换渲染
// 空字符串作为替换键 → 所有物体都使用此 shader，不区分 RenderType
Shader "Custom/DepthToLinear"
{
    SubShader
    {
        // 不指定 RenderType tag，配合空替换键使用
        // 这样所有可见物体（无论其原始 RenderType）都会被渲染

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct v2f
            {
                float4 pos : SV_POSITION;
                float depth : TEXCOORD0;
            };

            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                // 计算顶点在相机空间中的线性深度（米）
                // UnityObjectToViewPos: 物体空间 → 相机空间
                // 相机空间中 -Z 方向为前方，所以取负值得到正的深度
                o.depth = -UnityObjectToViewPos(v.vertex).z;
                return o;
            }

            float frag (v2f i) : SV_Target
            {
                return i.depth;
            }
            ENDCG
        }
    }

    FallBack Off
}
