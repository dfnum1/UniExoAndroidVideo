// =============================================================================
// KeylightChromaKey.shader
// 参考 AE Keylight 插件实现的多 Pass 色度抠像 Shader
// 包含: 高斯模糊、遮罩生成、遮罩处理、边缘抗锯齿、溢色抑制、合成输出
// =============================================================================
Shader "Hidden/KeylightChromaKey"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
    }

    CGINCLUDE
    #include "UnityCG.cginc"

    struct appdata
    {
        float4 vertex : POSITION;
        float2 uv : TEXCOORD0;
    };

    struct v2f
    {
        float2 uv : TEXCOORD0;
        float4 vertex : SV_POSITION;
    };

    // ---- 公共纹理与参数 ----
    sampler2D _MainTex;
    float4 _MainTex_TexelSize; // (1/width, 1/height, width, height)

    sampler2D _MatteTex;     // 已处理的遮罩纹理
    sampler2D _OriginalTex;  // 原始源纹理（未经预模糊）

    // Screen Settings
    float4 _ScreenColor;     // 屏幕颜色（要抠除的颜色）
    float _ScreenGain;       // 增益 (0~2, UI上为0~200)
    float _ScreenBalance;    // 平衡 (0~1, UI上为0~100)

    // Matte Processing
    float _ClipBlack;        // 裁切黑 (0~1, UI上为0~100)
    float _ClipWhite;        // 裁切白 (0~1, UI上为0~100)
    float _ShrinkGrow;       // 收缩/扩展 (像素单位)
    float _DespotBlack;      // 去黑斑 (0~1)
    float _DespotWhite;      // 去白斑 (0~1)

    // Blur
    float _BlurSize;         // 模糊大小
    float2 _BlurDir;         // 模糊方向 (1,0)=水平, (0,1)=垂直

    // Edge Anti-Aliasing
    float _EdgeAA;           // 边缘抗锯齿强度 (0~1, 0=关闭)
    float _EdgeAARadius;     // 采样半径（工作分辨率像素，约 1 像素 = 1 个输出像素）
    float _EdgeAAThreshold;  // 边缘检测阈值 (0~1)，低于此对比度的平坦区域不做处理

    // Spill Suppression
    float _SpillSuppression;     // 溢色抑制强度 (0~1)
    float _SpillTolerance;       // 溢色容差 (0~1)
    float _SpillDesaturate;      // 溢色去饱和 (0~1)
    float _SpillRange;           // 溢色范围 (0~1)
    float _SpillColorCorrection; // 溢色颜色校正 (0~1)
    float _LumaCorrection;      // 亮度校正 (-1~1)

    // View Mode
    int _ViewMode; // 0=FinalResult, 1=ScreenMatte, 2=IntermediateResult, 3=Source

    v2f vert(appdata v)
    {
        v2f o;
        o.vertex = UnityObjectToClipPos(v.vertex);
        o.uv = v.uv;
        return o;
    }

    // ---- 9-tap 高斯核权重 (sigma ≈ 1.5) ----
    // center, offset1, offset2, offset3, offset4
    static const float _GaussWeights[5] = { 0.2270270, 0.1945946, 0.1216216, 0.0540541, 0.0162162 };

    ENDCG

    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Cull Off ZWrite Off ZTest Always

        // =================================================================
        // Pass 0: 高斯模糊 (方向性，可用于预模糊和遮罩柔化)
        // 输入: _MainTex (任何格式)
        // 输出: 模糊后的纹理
        // =================================================================
        Pass
        {
            Name "GaussianBlur"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_blur

            float4 frag_blur(v2f i) : SV_Target
            {
                float2 texelSize = _MainTex_TexelSize.xy;
                float4 color = tex2D(_MainTex, i.uv) * _GaussWeights[0];

                [unroll]
                for (int j = 1; j < 5; j++)
                {
                    float2 offset = _BlurDir * _BlurSize * j * texelSize;
                    color += tex2D(_MainTex, i.uv + offset) * _GaussWeights[j];
                    color += tex2D(_MainTex, i.uv - offset) * _GaussWeights[j];
                }

                return color;
            }
            ENDCG
        }

        // =================================================================
        // Pass 1: 生成遮罩 (Color Difference Keying)
        // 输入: _MainTex (源纹理或预模糊后的纹理)
        // 输出: R通道 = 遮罩值 (0=透明/屏幕, 1=不透明/前景)
        // =================================================================
        Pass
        {
            Name "GenerateMatte"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_matte

            float4 frag_matte(v2f i) : SV_Target
            {
                float3 pixel = tex2D(_MainTex, i.uv).rgb;
                float3 screen = _ScreenColor.rgb;

                // 如果屏幕颜色几乎为黑色，无法抠像
                if (max(screen.r, max(screen.g, screen.b)) < 0.001)
                    return float4(1, 1, 1, 1);

                // 屏幕颜色作为“色差键”的参考：
                // 单主色幕（绿/蓝/红）用主通道超出量作参考；
                // 双主色幕（品红/青/黄）按屏幕色方向做向量投影，并用色度纯度加权。
                // 原实现只取一个主通道，对品红（R≈B，例如 #CC00C6）这类“两通道都很高、相减后只差一点”
                // 的幕色，pixelExcess 与 screenExcess 同比例缩小，比值被压到 ≈0.03，
                // 导致背景 alpha≈0.97 永远抠不掉。双主色幕必须按整个色向判定。
                float screenMax = max(screen.r, max(screen.g, screen.b));
                float screenMin = min(screen.r, min(screen.g, screen.b));
                float screenMid = screen.r + screen.g + screen.b - screenMax - screenMin;
                // 双主色：最大与中间通道的差 小于 中间与最小通道的差（两个高通道、一个低通道）
                bool isDual = (screenMax - screenMid) < (screenMid - screenMin);

                float screenPresence;
                if (isDual)
                {
                    // 双主色幕（品红/青/黄）：用“投影色度”计算像素的幕色存在度。
                    // 1) 投影：像素相对屏幕色的投影比例（0=无幕色, 1=纯幕色）
                    float3 sc = screen;
                    float scLen = dot(sc, sc);
                    if (scLen < 1e-6)
                        return float4(1, 1, 1, 1);

                    float proj = saturate(dot(pixel, sc) / scLen);

                    // 2) 同色度：像素在关键色方向上的分量 / 像素在色度空间的长度。
                    //    - 灰白前景（R≈G≈B 或 低饱和）：色度长度极小，投影值也低 -> ~0，不会被抠；
                    //    - 高饱和同色（背景本身）：色度方向与幕色方向一致 -> ~1，会被完整抠除；
                    //    - 别的颜色（如红色/绿色前景）：色度方向不同 -> 投影值接近 0。
                    float3 pixelChroma = pixel - dot(pixel, float3(0.299, 0.587, 0.114));
                    float3 screenChroma = sc - dot(sc, float3(0.299, 0.587, 0.114));
                    float scChroma = max(length(screenChroma), 0.001);
                    float pcChroma = length(pixelChroma);

                    float chromaSim = saturate(dot(pixelChroma, screenChroma) / (scChroma * max(pcChroma, 0.001)));
                    float chromaAmount = saturate(pcChroma / scChroma);

                    screenPresence = proj * chromaSim * chromaAmount;

                    // 应用增益（与单主色分支保持一致，Screen Gain 200 时最多到 2x）
                    screenPresence *= _ScreenGain;
                }
                else
                {
                    // 单主色幕（绿幕/蓝幕/红幕）沿用原“关键通道超出量”算法
                    float keyPixel, nonKey1Pixel, nonKey2Pixel;
                    float keyScreen, nonKey1Screen, nonKey2Screen;

                if (screen.g >= screen.r && screen.g >= screen.b)
                {
                    // 绿幕
                    keyPixel = pixel.g;     nonKey1Pixel = pixel.r;         nonKey2Pixel = pixel.b;
                    keyScreen = screen.g;   nonKey1Screen = screen.r;       nonKey2Screen = screen.b;
                }
                else if (screen.b >= screen.r && screen.b >= screen.g)
                {
                    // 蓝幕
                    keyPixel = pixel.b;     nonKey1Pixel = pixel.r;         nonKey2Pixel = pixel.g;
                    keyScreen = screen.b;   nonKey1Screen = screen.r;       nonKey2Screen = screen.g;
                }
                else
                {
                    // 红幕
                    keyPixel = pixel.r;     nonKey1Pixel = pixel.g;         nonKey2Pixel = pixel.b;
                    keyScreen = screen.r;   nonKey1Screen = screen.g;       nonKey2Screen = screen.b;
                }

                    // 计算非关键通道的参考值
                    // Screen Balance: 0 = 使用较大值(保守), 1 = 使用较小值(激进)
                    float nonKeyMaxP = max(nonKey1Pixel, nonKey2Pixel);
                    float nonKeyMinP = min(nonKey1Pixel, nonKey2Pixel);
                    float refPixel = lerp(nonKeyMaxP, nonKeyMinP, _ScreenBalance);

                    float nonKeyMaxS = max(nonKey1Screen, nonKey2Screen);
                    float nonKeyMinS = min(nonKey1Screen, nonKey2Screen);
                    float refScreen = lerp(nonKeyMaxS, nonKeyMinS, _ScreenBalance);

                    // 屏幕颜色的关键通道超出量
                    float screenExcess = keyScreen - refScreen;
                    if (screenExcess < 0.001)
                        return float4(1, 1, 1, 1);

                    // 当前像素的关键通道超出量
                    float pixelExcess = keyPixel - refPixel;

                    // 归一化得到屏幕存在度 (0=无屏幕色, 1=纯屏幕色)
                    screenPresence = pixelExcess / screenExcess;

                    // 应用增益
                    screenPresence *= _ScreenGain;
                }

                // Alpha: 0=透明(屏幕), 1=不透明(前景)
                float alpha = 1.0 - saturate(screenPresence);

                return float4(alpha, alpha, alpha, 1.0);
            }
            ENDCG
        }

        // =================================================================
        // Pass 2: 遮罩裁切 (Clip Black / Clip White)
        // 输入: _MainTex (遮罩纹理, R通道)
        // 输出: 裁切后的遮罩
        // =================================================================
        Pass
        {
            Name "MatteClip"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_clip

            float4 frag_clip(v2f i) : SV_Target
            {
                float matte = tex2D(_MainTex, i.uv).r;

                // Clip Black: 低于此值变为0
                // Clip White: 高于此值变为1
                float clipB = _ClipBlack;
                float clipW = _ClipWhite;

                // 确保有效范围
                clipW = max(clipW, clipB + 0.001);

                // 重映射
                matte = (matte - clipB) / (clipW - clipB);
                matte = saturate(matte);
                if(matte < 0.5) matte =0;

                return float4(matte, matte, matte, 1.0);
            }
            ENDCG
        }

        // =================================================================
        // Pass 3: 收缩/扩展 (Shrink/Grow - 形态学操作)
        // 输入: _MainTex (遮罩纹理)
        // 输出: 处理后的遮罩
        // =================================================================
        Pass
        {
            Name "ShrinkGrow"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_shrinkGrow
            #pragma target 3.0

            float4 frag_shrinkGrow(v2f i) : SV_Target
            {
                float matte = tex2Dlod(_MainTex, float4(i.uv, 0, 0)).r;

                float absSize = abs(_ShrinkGrow);
                if (absSize < 0.01)
                    return float4(matte, matte, matte, 1.0);

                int samples = clamp((int)ceil(absSize), 1, 8);
                float2 texelSize = _MainTex_TexelSize.xy;
                float result = matte;

                if (_ShrinkGrow < 0)
                {
                    // 收缩 (腐蚀) - 取最小值
                    result = 1.0;
                    for (int x = -samples; x <= samples; x++)
                    {
                        for (int y = -samples; y <= samples; y++)
                        {
                            float2 offset = float2(x, y) * absSize / samples * texelSize;
                            float s = tex2Dlod(_MainTex, float4(i.uv + offset, 0, 0)).r;
                            result = min(result, s);
                        }
                    }
                }
                else
                {
                    // 扩展 (膨胀) - 取最大值
                    result = 0.0;
                    for (int x = -samples; x <= samples; x++)
                    {
                        for (int y = -samples; y <= samples; y++)
                        {
                            float2 offset = float2(x, y) * absSize / samples * texelSize;
                            float s = tex2Dlod(_MainTex, float4(i.uv + offset, 0, 0)).r;
                            result = max(result, s);
                        }
                    }
                }

                return float4(result, result, result, 1.0);
            }
            ENDCG
        }

        // =================================================================
        // Pass 4: 去斑点 (Despot Black / Despot White)
        // 输入: _MainTex (遮罩纹理)
        // 输出: 清理后的遮罩
        // =================================================================
        Pass
        {
            Name "Despot"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_despot
            #pragma target 3.0

            float4 frag_despot(v2f i) : SV_Target
            {
                float matte = tex2Dlod(_MainTex, float4(i.uv, 0, 0)).r;
                float2 texelSize = _MainTex_TexelSize.xy;

                // 采样 3x3 邻域
                float sum = 0;
                float minVal = 1.0;
                float maxVal = 0.0;
                int count = 0;

                for (int x = -1; x <= 1; x++)
                {
                    for (int y = -1; y <= 1; y++)
                    {
                        float2 offset = float2(x, y) * texelSize;
                        float s = tex2Dlod(_MainTex, float4(i.uv + offset, 0, 0)).r;
                        sum += s;
                        minVal = min(minVal, s);
                        maxVal = max(maxVal, s);
                        count++;
                    }
                }

                float avg = sum / count;
                // 中值估算: 去掉最大最小值后的平均
                float medianEst = (sum - minVal - maxVal) / (count - 2);

                // 去黑斑: 如果当前像素很暗但邻域较亮，则提亮
                if (_DespotBlack > 0.001)
                {
                    float diff = avg - matte;
                    if (diff > 0 && matte < 0.5)
                    {
                        float strength = saturate(diff * 4.0) * _DespotBlack;
                        matte = lerp(matte, medianEst, strength);
                    }
                }

                // 去白斑: 如果当前像素很亮但邻域较暗，则压暗
                if (_DespotWhite > 0.001)
                {
                    float diff = matte - avg;
                    if (diff > 0 && matte > 0.5)
                    {
                        float strength = saturate(diff * 4.0) * _DespotWhite;
                        matte = lerp(matte, medianEst, strength);
                    }
                }

                return float4(matte, matte, matte, 1.0);
            }
            ENDCG
        }

        // =================================================================
        // Pass 5: 边缘抗锯齿 (Edge Anti-Aliasing)
        // 输入: _MainTex (遮罩纹理)
        // 输出: 边缘过渡带被平滑后的遮罩
        // 思路: 只对“局部有明显对比”的边缘像素做 3x3 高斯加权平均，
        //       用邻域覆盖率估计亚像素 alpha，实心/全透明区域保持原值，
        //       所以不会像 Screen Softness 那样把整张遮罩和细节一起糊掉。
        // =================================================================
        Pass
        {
            Name "MatteEdgeAA"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_edgeAA
            #pragma target 3.0

            float4 frag_edgeAA(v2f i) : SV_Target
            {
                float center = tex2D(_MainTex, i.uv).r;

                if (_EdgeAA < 0.001 || _EdgeAARadius < 0.01)
                    return float4(center, center, center, 1.0);

                // 采样半径按“工作分辨率像素”算，1 像素 ≈ 1 个输出像素，
                // 抗锯齿宽度不会随视频/输出分辨率变化
                float2 o = _MainTex_TexelSize.xy * _EdgeAARadius;

                float sL = tex2D(_MainTex, i.uv + float2(-o.x, 0.0)).r;
                float sR = tex2D(_MainTex, i.uv + float2( o.x, 0.0)).r;
                float sB = tex2D(_MainTex, i.uv + float2(0.0, -o.y)).r;
                float sT = tex2D(_MainTex, i.uv + float2(0.0,  o.y)).r;
                float sLB = tex2D(_MainTex, i.uv + float2(-o.x, -o.y)).r;
                float sLT = tex2D(_MainTex, i.uv + float2(-o.x,  o.y)).r;
                float sRB = tex2D(_MainTex, i.uv + float2( o.x, -o.y)).r;
                float sRT = tex2D(_MainTex, i.uv + float2( o.x,  o.y)).r;

                // 局部最小/最大值 → 判断当前像素是否位于边缘
                float mn = min(center, min(min(min(sL, sR), min(sB, sT)), min(min(sLB, sLT), min(sRB, sRT))));
                float mx = max(center, max(max(max(sL, sR), max(sB, sT)), max(max(sLB, sLT), max(sRB, sRT))));

                // 3x3 高斯加权平均 (权重 4/2/1，合计 16)，等价于 1 像素半径的覆盖率估计
                float avg = (center * 4.0
                           + (sL + sR + sB + sT) * 2.0
                           + (sLB + sLT + sRB + sRT)) * (1.0 / 16.0);

                // 局部对比度 → 边缘权重：平坦区域权重为 0，完全不参与抗锯齿。
                // 对比度达到阈值 2 倍以上视为真正的边缘，做满强度处理。
                float range = mx - mn;
                float edge = saturate((range - _EdgeAAThreshold) / max(_EdgeAAThreshold, 0.02));

                float aa = lerp(center, avg, edge * _EdgeAA);
                return float4(aa, aa, aa, 1.0);
            }
            ENDCG
        }

        // =================================================================
        // Pass 6: 最终合成 (溢色抑制 + 应用遮罩)
        // 输入: _MainTex = 原始源纹理, _MatteTex = 处理后的遮罩
        // 输出: RGBA (预乘Alpha 或 直通Alpha)
        // =================================================================
        Pass
        {
            Name "Composite"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_composite

            float4 frag_composite(v2f i) : SV_Target
            {
                float3 pixel = tex2D(_MainTex, i.uv).rgb;
                float matte = tex2D(_MatteTex, i.uv).r;
                float3 screen = _ScreenColor.rgb;

                // ---- 溢色抑制 (Spill Suppression) ----
                float3 corrected = pixel;

                // 幕色类型判定（与 GenerateMatte 保持一致）
                float screenMax = max(screen.r, max(screen.g, screen.b));
                float screenMin = min(screen.r, min(screen.g, screen.b));
                float screenMid = screen.r + screen.g + screen.b - screenMax - screenMin;
                bool isDualScreen = (screenMax - screenMid) < (screenMid - screenMin);

                if (_SpillSuppression > 0.001 && isDualScreen)
                {
                    // 双主色幕（品红/青/黄）：
                    // 原实现是“只看主通道超出量、只压单个通道”，对品红幕不成立：
                    // 品红溢色是 R、B 两个通道同时偏高、G 偏低，压哪一个单通道都无法去紫，
                    // 而“向互补色方向加量”的逻辑还会让前景更偏色。
                    // 统一做法：把幕色色度从像素色度里减去（屏幕色度投影法），只剔除“额外”的幕色，
                    // 其余颜色（黄、绿、肤色等）与幕色色度不正交时只按投影比例扣减，不会整体去饱和。
                    float3 sc = screen;
                    float scLen = dot(sc, sc);
                    if (scLen > 1e-6)
                    {
                        float3 scDir = sc / sqrt(scLen);
                        float proj = dot(pixel, scDir) / sqrt(scLen);

                        // 像素“自带”的幕色量：让幕色分量最多不超过其余通道所能解释的 1/2。
                        // proj=1 表示与幕色同比例（整块幕色），proj=0.5 表示一半被幕色成分占据。
                        float removed = saturate(proj - 0.5);
                        // 只剔除被判定为“溢色”的部分，强度由 Suppression 控制
                        removed *= _SpillSuppression;

                        // 用 Tolerance 控制“轻度溢色”的判定门槛：Tolerance 越大门槛越保守
                        removed *= (1.0 - saturate(_SpillTolerance) * 0.25);

                        // 减去被判定为溢色的幕色分量
                        corrected = pixel - sc * removed;

                        // 以溢色比例作为后续去饱和的权重，保持亮度水平
                        float spillWeight = saturate(removed * 2.0);
                        float luma = dot(pixel, float3(0.299, 0.587, 0.114));
                        corrected = corrected + (luma - dot(corrected, float3(0.299, 0.587, 0.114))) * spillWeight;

                        // 溢色区域去饱和（保留约 50%，避免肤色/紫发被洗白）
                        if (_SpillDesaturate > 0.001 && spillWeight > 0)
                        {
                            float luma2 = dot(corrected, float3(0.299, 0.587, 0.114));
                            corrected = lerp(corrected, float3(luma2, luma2, luma2), spillWeight * _SpillDesaturate * 0.5);
                        }
                    }
                }
                else if (_SpillSuppression > 0.001)
                {
                    float spillAmount = 0;

                    if (screen.g >= screen.r && screen.g >= screen.b)
                    {
                        // 绿幕溢色抑制
                        float nonKeyAvg = (pixel.r + pixel.b) * 0.5;
                        float nonKeyMax = max(pixel.r, pixel.b);
                        float limit = lerp(nonKeyMax, nonKeyAvg, _SpillTolerance);

                        spillAmount = max(0, pixel.g - limit);
                        corrected.g = lerp(pixel.g, min(pixel.g, limit), _SpillSuppression);
                    }
                    else if (screen.b >= screen.r && screen.b >= screen.g)
                    {
                        // 蓝幕溢色抑制
                        float nonKeyAvg = (pixel.r + pixel.g) * 0.5;
                        float nonKeyMax = max(pixel.r, pixel.g);
                        float limit = lerp(nonKeyMax, nonKeyAvg, _SpillTolerance);

                        spillAmount = max(0, pixel.b - limit);
                        corrected.b = lerp(pixel.b, min(pixel.b, limit), _SpillSuppression);
                    }
                    else
                    {
                        // 红幕溢色抑制
                        float nonKeyAvg = (pixel.g + pixel.b) * 0.5;
                        float nonKeyMax = max(pixel.g, pixel.b);
                        float limit = lerp(nonKeyMax, nonKeyAvg, _SpillTolerance);

                        spillAmount = max(0, pixel.r - limit);
                        corrected.r = lerp(pixel.r, min(pixel.r, limit), _SpillSuppression);
                    }

                    // 溢色范围加权
                    float spillWeight = saturate(spillAmount * _SpillRange * 4.0);

                    // 亮度校正: 补偿因去溢色导致的亮度损失
                    if (abs(_LumaCorrection) > 0.001 && spillAmount > 0)
                    {
                        float lumaOriginal = dot(pixel, float3(0.299, 0.587, 0.114));
                        float lumaCorrected = dot(corrected, float3(0.299, 0.587, 0.114));
                        float lumaLoss = lumaOriginal - lumaCorrected;
                        float correction = lumaLoss * _LumaCorrection;

                        corrected += correction * spillWeight;
                    }

                    // 溢色区域去饱和
                    if (_SpillDesaturate > 0.001 && spillWeight > 0)
                    {
                        float luma = dot(corrected, float3(0.299, 0.587, 0.114));
                        float desatAmount = spillWeight * _SpillDesaturate;
                        corrected = lerp(corrected, float3(luma, luma, luma), desatAmount);
                    }

                    // 溢色颜色校正: 将溢色区域向互补色方向偏移
                    if (_SpillColorCorrection > 0.001 && spillWeight > 0)
                    {
                        float corrAmount = spillWeight * _SpillColorCorrection * 0.15;
                        if (screen.g >= screen.r && screen.g >= screen.b)
                        {
                            corrected.r += corrAmount;
                            corrected.b += corrAmount * 0.5;
                        }
                        else if (screen.b >= screen.r && screen.b >= screen.g)
                        {
                            corrected.r += corrAmount * 0.5;
                            corrected.g += corrAmount;
                        }
                        else
                        {
                            corrected.g += corrAmount;
                            corrected.b += corrAmount * 0.5;
                        }
                    }

                    corrected = saturate(corrected);
                }

                // 视图模式 (Screen Matte / Intermediate / Source 三种调试视图直接返回)
                if (_ViewMode == 1)
                {
                    // Screen Matte 视图
                    return float4(matte, matte, matte, 1.0);
                }
                else if (_ViewMode == 2)
                {
                    // Intermediate Result 视图 (带溢色抑制，不带Alpha)
                    return float4(corrected, 1.0);
                }
                else if (_ViewMode == 3)
                {
                    // Source 视图
                    return float4(pixel, 1.0);
                }

                // Final Result: 直通Alpha (Straight Alpha)
                // 抠掉的区域如果被前景色污染过（半透明边缘），按 matte 把溢色权重再压一次，
                // 避免右下角鱼钩这类细线上残留紫色。
                return float4(lerp(pixel, corrected, saturate(matte * 1.2)), matte);
            }
            ENDCG
        }
    }

    FallBack Off
}
