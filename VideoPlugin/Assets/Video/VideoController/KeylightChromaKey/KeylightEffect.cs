/********************************************************************
生成日期:	04:24:2026
类    名: 	KeylightEffect
作    者:	HappLI
描    述:	支持: 色度抠像、遮罩处理、边缘抗锯齿、溢色抑制、多种视图模式
            参考 AE Keylight 插件的 Unity 绿幕/蓝幕抠像效果组件
*********************************************************************/
using UnityEngine;

namespace GameApp.UIComponent
{
    /// <summary>
    /// 视图模式 - 对应 AE Keylight 的 View 选项
    /// </summary>
    public enum ViewMode
    {
        /// <summary>最终合成结果（带Alpha通道）</summary>
        FinalResult = 0,
        /// <summary>仅显示遮罩（黑白图）</summary>
        ScreenMatte = 1,
        /// <summary>中间结果（带溢色抑制，不带Alpha）</summary>
        IntermediateResult = 2,
        /// <summary>原始源画面</summary>
        Source = 3
    }
    public enum DownSampleMode
    {
        None = 0,
        x2 = 1,
        x4 = 2,
        x8 = 3
    }
    [System.Serializable]
    public class KeylightEffect
    {
        static int _MatteTexID = Shader.PropertyToID("_MatteTex");
        static int _ScreenColorID = Shader.PropertyToID("_ScreenColor");
        static int _ScreenGainID = Shader.PropertyToID("_ScreenGain");
        static int _ScreenBalanceID = Shader.PropertyToID("_ScreenBalance");
        static int _ClipBlackID = Shader.PropertyToID("_ClipBlack");
        static int _ClipWhiteID = Shader.PropertyToID("_ClipWhite");
        static int _ShrinkGrowID = Shader.PropertyToID("_ShrinkGrow");
        static int _DespotBlackID = Shader.PropertyToID("_DespotBlack");
        static int _DespotWhiteID = Shader.PropertyToID("_DespotWhite");
        static int _SpillSuppressionID = Shader.PropertyToID("_SpillSuppression");
        static int _SpillToleranceID = Shader.PropertyToID("_SpillTolerance");
        static int _SpillDesaturateID = Shader.PropertyToID("_SpillDesaturate");
        static int _SpillRangeID = Shader.PropertyToID("_SpillRange");
        static int _SpillColorCorrectionID = Shader.PropertyToID("_SpillColorCorrection");
        static int _LumaCorrectionID = Shader.PropertyToID("_LumaCorrection");
        static int _ViewModeID = Shader.PropertyToID("_ViewMode");

        static int _BlurSizeID = Shader.PropertyToID("_BlurSize");
        static int _BlurDirID = Shader.PropertyToID("_BlurDir");

        static int _EdgeAAID = Shader.PropertyToID("_EdgeAA");
        static int _EdgeAARadiusID = Shader.PropertyToID("_EdgeAARadius");
        static int _EdgeAAThresholdID = Shader.PropertyToID("_EdgeAAThreshold");

        // =================================================================
        // 屏幕设置 (Screen Settings)
        // =================================================================
        [Header("Screen Settings 屏幕设置")]

        [Tooltip("要抠除的屏幕颜色（用吸管工具从绿幕上取色）")]
        public Color screenColor = new Color(0f, 1f, 0f, 1f);

        [Tooltip("抠像增益 - 越高抠像越激进 (默认100)")]
        [Range(0f, 200f)]
        public float screenGain = 100f;

        [Tooltip("非关键通道平衡 - 调节两个非关键通道的权重 (默认50)")]
        [Range(0f, 100f)]
        public float screenBalance = 50f;

        [Tooltip("预模糊 - 对源画面模糊后再生成遮罩，可减少噪点 (默认0)")]
        [Range(0f, 20f)]
        public float screenPreBlur = 0f;

        [Tooltip("Down Sample")]
        public DownSampleMode drawSampleMode = DownSampleMode.None;


        // =================================================================
        // 遮罩处理 (Screen Matte)
        // =================================================================
        [Header("Screen Matte 遮罩处理")]

        [Tooltip("裁切黑 - 低于此值的遮罩区域变为全透明 (默认10)")]
        [Range(0f, 100f)]
        public float clipBlack = 10f;

        [Tooltip("裁切白 - 高于此值的遮罩区域变为全不透明 (默认90)")]
        [Range(0f, 100f)]
        public float clipWhite = 90f;

        [Tooltip("收缩/扩展 - 负值收缩遮罩边缘，正值扩展 (默认0)")]
        [Range(-10f, 10f)]
        public float screenShrinkGrow = 0f;

        [Tooltip("遮罩柔化 - 对最终遮罩进行模糊 (默认0)")]
        [Range(0f, 20f)]
        public float screenSoftness = 0f;

        [Tooltip("去黑斑 - 移除遮罩中孤立的黑色斑点 (默认0)")]
        [Range(0f, 100f)]
        public float screenDespotBlack = 0f;

        [Tooltip("去白斑 - 移除遮罩中孤立的白色斑点 (默认0)")]
        [Range(0f, 100f)]
        public float screenDespotWhite = 0f;

        // =================================================================
        // 边缘抗锯齿 (Edge Anti-Aliasing)
        // =================================================================
        [Header("Edge AA 边缘抗锯齿")]

        [Tooltip("边缘抗锯齿强度 - 只平滑遮罩的 0~1 过渡带，实心区域不受影响 (默认100)")]
        [Range(0f, 100f)]
        public float edgeAntiAliasing = 100f;

        [Tooltip("抗锯齿采样半径（工作分辨率像素，1≈1个输出像素；越大越柔）")]
        [Range(0.5f, 2f)]
        public float edgeAARadius = 2f;

        [Tooltip("边缘检测阈值 - 局部对比低于该值的平坦区域不参与抗锯齿，避免噪点被放大")]
        [Range(0f, 50f)]
        public float edgeAAThreshold = 5f;

        // =================================================================
        // 溢色抑制 (Spill Suppression)
        // =================================================================
        [Header("Spill Suppression 溢色抑制")]

        [Tooltip("溢色抑制强度 - 移除前景上的屏幕色反光 (默认100)")]
        [Range(0f, 100f)]
        public float spillSuppression = 100f;

        [Tooltip("溢色容差 - 控制判定为溢色的阈值 (默认50)")]
        [Range(0f, 100f)]
        public float spillTolerance = 50f;

        [Tooltip("溢色区域去饱和 - 降低溢色区域的色彩饱和度 (默认50)")]
        [Range(0f, 100f)]
        public float spillDesaturate = 50f;

        [Tooltip("溢色影响范围 (默认50)")]
        [Range(0f, 100f)]
        public float spillRange = 50f;

        [Tooltip("溢色颜色校正 - 向互补色方向偏移溢色区域 (默认50)")]
        [Range(0f, 100f)]
        public float spillColorCorrection = 50f;

        [Tooltip("亮度校正 - 补偿去溢色导致的亮度变化 (默认0)")]
        [Range(-100f, 100f)]
        public float lumaCorrection = 0f;

        // =================================================================
        // 视图模式 (View)
        // =================================================================
        [Header("View 视图设置")]

        [Tooltip("当前视图模式")]
        public ViewMode viewMode = ViewMode.FinalResult;

        // =================================================================
        // 输出设置 (Output)
        // =================================================================
        [Header("Output 输出设置")]

        [Tooltip("按 UI 实际显示的设备像素合成遮罩。开启后抠像按设备像素计算，避免高分屏把视频分辨率放大导致边缘发糊")]
        public bool renderAtDisplayResolution = true;

        [Tooltip("输出分辨率上限 = 视频分辨率 × 该倍数（高分屏上小视频过度放大只会浪费性能）")]
        [Range(1f, 4f)]
        public float maxOutputScale = 2f;

        [Tooltip("输出分辨率下限 = 视频分辨率 × 该倍数（UI 显示区域很小时避免过度降质）")]
        [Range(0.2f, 1f)]
        public float minOutputScale = 0.5f;

        // =================================================================
        // 内部变量
        // =================================================================
        RenderTexture               m_outputTexture;
        private Material            m_material;
        private RenderTexture       m_autoOutputRT;
        private bool                m_initialized = false;
        static private Shader       ms_shader;

        // Shader Pass 索引
        private const int PASS_BLUR = 0;
        private const int PASS_GENERATE_MATTE = 1;
        private const int PASS_MATTE_CLIP = 2;
        private const int PASS_SHRINK_GROW = 3;
        private const int PASS_DESPOT = 4;
        private const int PASS_EDGE_AA = 5;
        private const int PASS_COMPOSITE = 6;
        //-----------------------------------------------------------
        public void Process(Texture source, UnityEngine.UI.RawImage rawImage)
        {
            Process(source, rawImage, true);
        }
        //-----------------------------------------------------------
        /// <summary>
        /// 处理并输出到 rawImage。
        /// </summary>
        /// <param name="useDisplayResolution">
        /// false 时强制按视频分辨率合成。
        /// 给 autoNativeSize 用：该模式下 RawImage.SetNativeSize() 会把当前 texture（即本组件的输出 RT）
        /// 的像素尺寸直接写进 rectTransform.sizeDelta（canvas 单位），如果输出 RT 同时又按 rect 的
        /// 像素尺寸推导，就会形成 “像素 → canvas 单位 → 像素” 的反馈环：
        /// scaleFactor&lt;1 时每轮都变小（一直缩到 minOutputScale 的下限，表现为视频缩成一半），
        /// scaleFactor&gt;1 时则一路放大到屏幕上限。所以这种布局必须钉死视频分辨率。
        /// </param>
        public void Process(Texture source, UnityEngine.UI.RawImage rawImage, bool useDisplayResolution)
        {
            if (source == null) return;

            int width = source.width;
            int height = source.height;
            if (useDisplayResolution)
                ResolveOutputSize(source, rawImage, ref width, ref height);

            RenderTexture dest = GetOutputTexture(width, height, useDisplayResolution);
            if (dest == null) return;

            Process(source, dest);

            if (rawImage != null)
            {
                rawImage.texture = dest;
            }
        }
        //-----------------------------------------------------------
        /// <summary>
        /// 计算合成/遮罩的工作分辨率（默认 = UI 实际显示的设备像素）。
        /// 之前整条链路按视频分辨率跑，结果再被 RawImage 双线性放大到设备像素，
        /// 高分屏上 alpha 边缘会被插值拉宽成糊边；这里直接按显示像素来算。
        /// </summary>
        private void ResolveOutputSize(Texture source, UnityEngine.UI.RawImage rawImage, ref int width, ref int height)
        {
            if (!renderAtDisplayResolution || rawImage == null) return;

            Rect rect = rawImage.rectTransform.rect;
            Canvas canvas = rawImage.canvas;
            // WorldSpace 下 rect*scaleFactor 不是像素，直接退回视频分辨率
            if (canvas == null || canvas.renderMode == RenderMode.WorldSpace) return;
            float scale = canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;

            float pixelsW = Mathf.Abs(rect.width) * scale;
            float pixelsH = Mathf.Abs(rect.height) * scale;
            if (pixelsW < 16f || pixelsH < 16f) return; // 布局还没算好，先用视频分辨率

            int loW = Mathf.Max(16, Mathf.RoundToInt(source.width * minOutputScale));
            int loH = Mathf.Max(16, Mathf.RoundToInt(source.height * minOutputScale));
            int hiW = Mathf.CeilToInt(source.width * Mathf.Max(1f, maxOutputScale));
            int hiH = Mathf.CeilToInt(source.height * Mathf.Max(1f, maxOutputScale));

            // 显示区域不可能比屏幕还大
            if (Screen.width > 0) hiW = Mathf.Min(hiW, Screen.width);
            if (Screen.height > 0) hiH = Mathf.Min(hiH, Screen.height);

            width = Mathf.Clamp(Mathf.RoundToInt(pixelsW), Mathf.Min(loW, hiW), hiW);
            height = Mathf.Clamp(Mathf.RoundToInt(pixelsH), Mathf.Min(loH, hiH), hiH);
        }
        //-----------------------------------------------------------
        public void Initialize()
        {
            if (m_initialized) return;

            if(ms_shader == null)
                ms_shader = Shader.Find("Hidden/KeylightChromaKey");
            if (ms_shader == null)
            {
                Debug.LogError("[KeylightEffect] 找不到 Shader: Hidden/KeylightChromaKey");
                return;
            }

            m_material = new Material(ms_shader);
            m_material.hideFlags = HideFlags.HideAndDontSave;

            m_initialized = true;
        }
        //-----------------------------------------------------------
        public void Cleanup()
        {
            if (m_material != null)
            {
                if (Application.isPlaying)
                    Object.Destroy(m_material);
                else
                    Object.DestroyImmediate(m_material);
                m_material = null;
            }

            if (m_autoOutputRT != null)
            {
                m_autoOutputRT.Release();
                if (Application.isPlaying)
                    Object.Destroy(m_autoOutputRT);
                else
                    Object.DestroyImmediate(m_autoOutputRT);
                m_autoOutputRT = null;
            }

            m_initialized = false;
        }
        //-----------------------------------------------------------
        private RenderTexture GetOutputTexture(int width, int height, bool allowSizeDeadBand = true)
        {
            // 优先使用手动指定的输出纹理
            if (m_outputTexture != null)
                return m_outputTexture;

            int maxSize = Mathf.Max(16, SystemInfo.maxTextureSize);
            width = Mathf.Clamp(width, 16, maxSize);
            height = Mathf.Clamp(height, 16, maxSize);

            // 迟滞：面板尺寸动画、Canvas 重建时不要每帧重建 RT。
            // 但 autoNativeSize 那类“RT 尺寸会被写回 rect”的布局必须精确匹配，否则 rect 会一直偏一点。
            bool needCreate = m_autoOutputRT == null;
            if (!needCreate)
            {
                int tolW = allowSizeDeadBand ? Mathf.Max(32, width / 4) : 0;
                int tolH = allowSizeDeadBand ? Mathf.Max(32, height / 4) : 0;
                needCreate = Mathf.Abs(m_autoOutputRT.width - width) > tolW ||
                             Mathf.Abs(m_autoOutputRT.height - height) > tolH;
            }

            if (needCreate)
            {
                if (m_autoOutputRT != null)
                {
                    m_autoOutputRT.Release();
                    if (Application.isPlaying)
                        Object.Destroy(m_autoOutputRT);
                    else
                        Object.DestroyImmediate(m_autoOutputRT);
                    m_autoOutputRT = null;
                }

                m_autoOutputRT = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
                m_autoOutputRT.name = "KeylightOutput";
                m_autoOutputRT.filterMode = FilterMode.Bilinear;
                m_autoOutputRT.Create();

#if USE_DEBUG
                Debug.LogFormat("[Keylight] 输出分辨率重建: {0}x{1}（遮罩/合成按此分辨率执行）", m_autoOutputRT.width, m_autoOutputRT.height);
#endif
            }

            return m_autoOutputRT;
        }
        //-----------------------------------------------------------
        public RenderTexture GetCurrentOutput()
        {
            if (m_outputTexture != null) return m_outputTexture;
            return m_autoOutputRT;
        }
        //-----------------------------------------------------------
        public void Process(Texture source, RenderTexture destination)
        {
            if (!m_initialized) Initialize();
            if (m_material == null || source == null || destination == null) return;

            int videoWidth = Mathf.Max(1, source.width);
            int videoHeight = Mathf.Max(1, source.height);

            // ---- 工作分辨率（遮罩）----
            // 取 max(输出分辨率, 视频分辨率)：
            //  · 输出比视频大（高分屏/2K 屏）→ 遮罩按设备像素生成，alpha 边缘就是设备像素精度，
            //    不会再被 RawImage 双线性放大一次（高分屏糊边的主因）；
            //  · 输出比视频小（小尺寸控件）→ 保持视频分辨率，避免降采样导致遮罩出现噪点。
            // shader 的每个 pass 都是按“目标 RT”逐像素执行的，所以这里只改 RT 尺寸就等价于
            // “先把画面放大到设备分辨率，再逐设备像素抠像”。
            int maxSize = Mathf.Max(16, SystemInfo.maxTextureSize);
            int width = Mathf.Min(Mathf.Max(Mathf.Max(1, destination.width), videoWidth), maxSize);
            int height = Mathf.Min(Mathf.Max(Mathf.Max(1, destination.height), videoHeight), maxSize);

            // 半径类参数（柔化/收缩）语义是“视频像素”，换算到工作分辨率后视觉宽度不随输出分辨率变化
            float pixelScale = (float)height / videoHeight;

            switch(drawSampleMode)
            {
                case DownSampleMode.x2:
                    width /= 2;
                    height /= 2;
                    break;
                case DownSampleMode.x4:
                    width /= 4;
                    height /= 4;
                    break;
                case DownSampleMode.x8:
                    width /= 8;
                    height /= 8;
                    break;
            }
            width = Mathf.Max(1, width);
            height = Mathf.Max(1, height);

            // 设置公共 Shader 参数
            SetShaderParams(pixelScale);

            // ---- Step 1: 预模糊 (Screen Pre-blur) ----
            // 仍在视频分辨率上做，避免“先放大再模糊”既慢又更容易糊
            RenderTexture preBlurred = null;
            if (screenPreBlur > 0.01f)
            {
                preBlurred = DoBlur(source, videoWidth, videoHeight, screenPreBlur);
            }

            Texture matteSource = preBlurred != null ? (Texture)preBlurred : source;

            // ---- Step 2: 生成遮罩 (Generate Matte) ----
            // matteSource 是视频分辨率，这里向 width×height 放大采样，
            // 等价于“先把画面放大到设备分辨率，再逐设备像素抠像”
            RenderTexture matteRT = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(matteSource, matteRT, m_material, PASS_GENERATE_MATTE);

            // 释放预模糊临时纹理
            if (preBlurred != null)
                RenderTexture.ReleaseTemporary(preBlurred);

            // ---- Step 3: 遮罩裁切 (Clip Black / Clip White) ----
            RenderTexture clippedRT = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(matteRT, clippedRT, m_material, PASS_MATTE_CLIP);
            RenderTexture.ReleaseTemporary(matteRT);
            matteRT = clippedRT;

            // ---- Step 4: 遮罩柔化 (Screen Softness) ----
            if (screenSoftness > 0.01f)
            {
                // 半径按视频像素语义换算：柔化宽度不随输出分辨率变化
                RenderTexture softened = DoBlur(matteRT, width, height, screenSoftness * pixelScale);
                RenderTexture.ReleaseTemporary(matteRT);
                matteRT = softened;
            }

            // ---- Step 5: 收缩/扩展 (Shrink/Grow) ----
            if (Mathf.Abs(screenShrinkGrow) > 0.01f)
            {
                RenderTexture shrunkRT = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(matteRT, shrunkRT, m_material, PASS_SHRINK_GROW);
                RenderTexture.ReleaseTemporary(matteRT);
                matteRT = shrunkRT;
            }

            // ---- Step 6: 去斑点 (Despot) ----
            if (screenDespotBlack > 0.01f || screenDespotWhite > 0.01f)
            {
                RenderTexture despottedRT = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(matteRT, despottedRT, m_material, PASS_DESPOT);
                RenderTexture.ReleaseTemporary(matteRT);
                matteRT = despottedRT;
            }

            // ---- Step 7: 边缘抗锯齿 (Edge AA) ----
            // 抗锯齿的目标是“输出像素级”的锯齿，所以只有在遮罩没有被降采样时才值得做。
            // 开了 Down Sample 时遮罩本身是低分辨率，合成时会双线性放大，边缘已经平滑，
            // 再在这个粗糙分辨率上做 3x3 平均只会让边缘额外发虚（1 texel = N 个输出像素）。
            if (edgeAntiAliasing > 0.01f &&
                width >= destination.width && height >= destination.height)
            {
                RenderTexture aaRT = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(matteRT, aaRT, m_material, PASS_EDGE_AA);
                RenderTexture.ReleaseTemporary(matteRT);
                matteRT = aaRT;
            }

            // ---- Step 8: 最终合成 (Composite) ----
            // 从原始视频纹理采样、往输出分辨率上合成（双线性放大只做这一次），
            // 遮罩与输出同分辨率，1:1 采样，不会二次插值
            m_material.SetTexture(_MatteTexID, matteRT);
            Graphics.Blit(source, destination, m_material, PASS_COMPOSITE);

            // 释放遮罩临时纹理
            RenderTexture.ReleaseTemporary(matteRT);
        }
        //-----------------------------------------------------------
        private void SetShaderParams(float pixelScale)
        {
            // Screen Settings
            m_material.SetColor(_ScreenColorID, screenColor);
            m_material.SetFloat(_ScreenGainID, screenGain / 100f);
            m_material.SetFloat(_ScreenBalanceID, screenBalance / 100f);

            // Matte Processing
            m_material.SetFloat(_ClipBlackID, clipBlack / 100f);
            m_material.SetFloat(_ClipWhiteID, clipWhite / 100f);
            m_material.SetFloat(_ShrinkGrowID, screenShrinkGrow * pixelScale);
            m_material.SetFloat(_DespotBlackID, screenDespotBlack / 100f);
            m_material.SetFloat(_DespotWhiteID, screenDespotWhite / 100f);

            // Edge Anti-Aliasing
            m_material.SetFloat(_EdgeAAID, edgeAntiAliasing / 100f);
            m_material.SetFloat(_EdgeAARadiusID, Mathf.Max(0.01f, edgeAARadius));
            m_material.SetFloat(_EdgeAAThresholdID, edgeAAThreshold / 100f);

            // Spill Suppression
            m_material.SetFloat(_SpillSuppressionID, spillSuppression / 100f);
            m_material.SetFloat(_SpillToleranceID, spillTolerance / 100f);
            m_material.SetFloat(_SpillDesaturateID, spillDesaturate / 100f);
            m_material.SetFloat(_SpillRangeID, spillRange / 100f);
            m_material.SetFloat(_SpillColorCorrectionID, spillColorCorrection / 100f);
            m_material.SetFloat(_LumaCorrectionID, lumaCorrection / 100f);

            // View Mode
            m_material.SetInt(_ViewModeID, (int)viewMode);
        }
        //-----------------------------------------------------------
        private RenderTexture DoBlur(Texture source, int width, int height, float blurSize)
        {
            // 计算迭代次数（每次迭代模糊半径约为3像素，多次迭代实现更大模糊）
            int iterations = Mathf.Max(1, Mathf.CeilToInt(blurSize / 3f));
            float perPassSize = blurSize / iterations;

            RenderTexture current = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            RenderTexture temp = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);

            // 首次迭代从 source 开始
            Texture blurSource = source;

            for (int i = 0; i < iterations; i++)
            {
                m_material.SetFloat(_BlurSizeID, perPassSize);

                // 水平模糊
                m_material.SetVector(_BlurDirID, new Vector4(1, 0, 0, 0));
                Graphics.Blit(blurSource, temp, m_material, PASS_BLUR);

                // 垂直模糊
                m_material.SetVector(_BlurDirID, new Vector4(0, 1, 0, 0));
                Graphics.Blit(temp, current, m_material, PASS_BLUR);

                // 后续迭代从 current 开始
                blurSource = current;
            }

            RenderTexture.ReleaseTemporary(temp);
            return current;
        }
        //-----------------------------------------------------------
        /// <summary>
        /// 从纹理上指定的UV坐标拾取屏幕颜色
        /// 可用于实现吸管工具
        /// </summary>
        /// <param name="texture">源纹理</param>
        /// <param name="uv">UV坐标 (0~1)</param>
        public void PickScreenColor(Texture2D texture, Vector2 uv)
        {
            if (texture == null) return;

            int x = Mathf.Clamp(Mathf.FloorToInt(uv.x * texture.width), 0, texture.width - 1);
            int y = Mathf.Clamp(Mathf.FloorToInt(uv.y * texture.height), 0, texture.height - 1);

            screenColor = texture.GetPixel(x, y);
            screenColor.a = 1f;
        }
        //-----------------------------------------------------------
        /// <summary>
        /// 从 RenderTexture 上指定的UV坐标拾取屏幕颜色
        /// </summary>
        /// <param name="rt">源 RenderTexture</param>
        /// <param name="uv">UV坐标 (0~1)</param>
        public void PickScreenColor(RenderTexture rt, Vector2 uv)
        {
            if (rt == null) return;

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;

            Texture2D temp = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            int x = Mathf.Clamp(Mathf.FloorToInt(uv.x * rt.width), 0, rt.width - 1);
            int y = Mathf.Clamp(Mathf.FloorToInt(uv.y * rt.height), 0, rt.height - 1);
            temp.ReadPixels(new Rect(x, y, 1, 1), 0, 0);
            temp.Apply();

            screenColor = temp.GetPixel(0, 0);
            screenColor.a = 1f;

            RenderTexture.active = prev;

            if (Application.isPlaying)
                Object.Destroy(temp);
            else
                Object.DestroyImmediate(temp);
        }
        //-----------------------------------------------------------
        /// <summary>
        /// 重置所有参数到默认值
        /// </summary>
        public void ResetToDefaults()
        {
            screenColor = new Color(0f, 1f, 0f, 1f);
            screenGain = 100f;
            screenBalance = 50f;
            screenPreBlur = 0f;

            clipBlack = 10f;
            clipWhite = 90f;
            screenShrinkGrow = 0f;
            screenSoftness = 0f;
            screenDespotBlack = 0f;
            screenDespotWhite = 0f;

            edgeAntiAliasing = 100f;
            edgeAARadius = 1f;
            edgeAAThreshold = 5f;

            spillSuppression = 100f;
            spillTolerance = 50f;
            spillDesaturate = 50f;
            spillRange = 50f;
            spillColorCorrection = 50f;
            lumaCorrection = 0f;

            viewMode = ViewMode.FinalResult;
        }
    }
}
