Shader "ReunionMovement/UI/ImageEx"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" { }
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _TextureSize ("Texture Size", Vector) = (1, 1, 1, 1)
        
        _DrawShape ("绘制形状", int) = 2
        
        _StrokeWidth ("线条宽度", float) = 0
        _StrokeFill ("描边填充比例", Range(0,1)) = 0
        _FalloffDistance ("衰减距离", float) = 0.5
        _ShapeSoftness ("形状软边", Range(0.001, 8)) = 1
        _Dither ("抖动", int) = 0

        // -------------------- Shape Operand（单操作数 Combine） --------------------
        _GearOperandEnabled ("操作数开关", float) = 0
        _GearOperandCenterSize ("操作数中心/尺寸", Vector) = (0.5, 0.5, 0.2, 0.2)
        _GearOperandShape ("操作数形状", float) = 0
        _GearOperandOp ("操作数运算", float) = 0
        _GearOperandSmoothing ("操作数平滑", float) = 0.02
        _GearOperandCorner ("操作数圆角", float) = 0.08

        // -------------------- Ripple（8 波） --------------------
        _RippleCount ("Ripple Count", float) = 0
        _RippleSpeed ("Ripple Speed", float) = 0.9
        _RippleWidth ("Ripple Width", float) = 0.035
        _RippleSoftness ("Ripple Softness", float) = 1
        _RippleStrength ("Ripple Strength", float) = 1
        _RippleColor ("Ripple Color", Color) = (1, 1, 1, 1)

        // -------------------- 软遮罩（Soft Mask） --------------------
        _GearMaskEnabled ("软遮罩开关", int) = 0
        _GearMaskRect ("软遮罩矩形", Vector) = (0, 0, 1, 1)
        _GearMaskRadius ("软遮罩圆角", float) = 0
        _GearMaskSoftness ("软遮罩羽化", float) = 0
        _GearMaskInvert ("软遮罩反转", int) = 0
        _GearMaskShape ("软遮罩形状", float) = 0
        _GearMask2Enabled ("第二层软遮罩开关", int) = 0
        _GearMask2Rect ("第二层软遮罩矩形", Vector) = (0, 0, 1, 1)
        _GearMask2Radius ("第二层软遮罩圆角", float) = 0
        _GearMask2Softness ("第二层软遮罩羽化", float) = 0
        _GearMask2Invert ("第二层软遮罩反转", int) = 0
        _GearMask2Shape ("第二层软遮罩形状", float) = 0
        _PixelWorldScale ("像素与世界单位之间的缩放比例", Range(0.01, 5)) = 1
        _ShapeRotation ("形状旋转", float) = 0
        _ConstrainRotation("约束旋转", int) = 0
        _FlipHorizontal ("水平翻转", int) = 0
        _FlipVertical ("垂直翻转", int) = 0
        
        _RectangleCornerRadius ("矩形四个角的圆角半径", Vector) = (0, 0, 0, 0)
        _CircleRadius ("圆半径", float) = 0
        _CircleFitRadius ("拟合圆半径", float) = 0
        _PentagonCornerRadius ("定义五边形的四个角的圆角半径", Vector) = (0, 0, 0, 0)
        _PentagonTipRadius ("五边形顶部尖角的圆角半径", float) = 0
        _PentagonTipSize ("五边形顶部尖角的大小", float) = 0
        _TriangleCornerRadius ("三角形三个角的圆角半径", Vector) = (0, 0, 0, 0)
        _HexagonTipSize ("六边形顶部尖角的大小", Vector) = (0, 0, 0, 0)
        _HexagonTipRadius ("六边形顶部尖角的圆角半径", Vector) = (0, 0, 0, 0)
        _HexagonCornerRadius ("六边形六个角的圆角半径", Vector) = (0, 0, 0, 0)
        _ChamferBoxSize ("倒角盒子尺寸", Vector) = (0.8, 0.4, 0, 0)
        _ChamferBoxRadius ("倒角半径", Vector) = (0.15, 0.15, 0.15, 0.15)
        _QuadTopLeft ("四边形左上偏移", Vector) = (0, 0, 0, 0)
        _QuadTopRight ("四边形右上偏移", Vector) = (0, 0, 0, 0)
        _QuadBottomLeft ("四边形左下偏移", Vector) = (0, 0, 0, 0)
        _QuadBottomRight ("四边形右下偏移", Vector) = (0, 0, 0, 0)
        _NStarPolygonSideCount ("星形多边形的边数", float) = 3
        _NStarPolygonInset ("星形多边形的内凹程度", float) = 2
        _NStarPolygonCornerRadius ("星形多边形角的圆角半径", float) = 0
        _NStarPolygonOffset ("星形多边形的偏移量", Vector) = (0, 0, 0, 0)

        _EnableGradient ("启用渐变效果", int) = 0
        _GradientType ("渐变的类型", int) = 0
        _GradientInterpolationType ("渐变的插值方式", int) = 0
        _GradientOutline ("渐变应用到 SDF 描边（Local）", int) = 0
        _GradientGlow ("渐变应用到边缘辉光（Local）", int) = 0
        _GradientRotation ("渐变旋转", float) = 0
        _GradientColor0 ("渐变颜色 0", Vector) = (0, 0, 0, 0)
        _GradientColor1 ("渐变颜色 1", Vector) = (1, 1, 1, 1)
        _GradientColor2 ("渐变颜色 2", Vector) = (0, 0, 0, 0)
        _GradientColor3 ("渐变颜色 3", Vector) = (0, 0, 0, 0)
        _GradientColor4 ("渐变颜色 4", Vector) = (0, 0, 0, 0)
        _GradientColor5 ("渐变颜色 5", Vector) = (0, 0, 0, 0)
        _GradientColor6 ("渐变颜色 6", Vector) = (0, 0, 0, 0)
        _GradientColor7 ("渐变颜色 7", Vector) = (0, 0, 0, 0)
        _GradientColorLength ("渐变颜色的数量", int) = 0
        _GradientAlpha0 ("渐变透明度 0", Vector) = (1, 0, 0, 0)
        _GradientAlpha1 ("渐变透明度 1", Vector) = (1, 1, 0, 0)
        _GradientAlpha2 ("渐变透明度 2", Vector) = (0, 0, 0, 0)
        _GradientAlpha3 ("渐变透明度 3", Vector) = (0, 0, 0, 0)
        _GradientAlpha4 ("渐变透明度 4", Vector) = (0, 0, 0, 0)
        _GradientAlpha5 ("渐变透明度 5", Vector) = (0, 0, 0, 0)
        _GradientAlpha6 ("渐变透明度 6", Vector) = (0, 0, 0, 0)
        _GradientAlpha7 ("渐变透明度 7", Vector) = (0, 0, 0, 0)
        _GradientAlphaLength ("渐变透明度的数量", int) = 0
        _CornerGradientColor0 ("角0渐变效果", Color) = (1, 0, 0, 1)
        _CornerGradientColor1 ("角1渐变效果", Color) = (0, 1, 0, 1)
        _CornerGradientColor2 ("角2渐变效果", Color) = (0, 0, 1, 1)
        _CornerGradientColor3 ("角3渐变效果", Color) = (0, 0, 0, 1)
        
        _OutlineWidth ("轮廓宽", float) = 0
        _OutlineColor ("轮廓颜色", Color) = (0, 0, 0, 1)
        // 虚线开关、自定义时间
        _EnableDashedOutline ("启用虚线轮廓", int) = 0 
        _CustomTime ("自定义时间值", Float) = 0
        _DashLength ("虚线长度（像素）", float) = 0
        _DashGap ("虚线间隔（像素）", float) = 14
        _DashSoftness ("虚线柔边", Range(0, 1)) = 0
        _DashRounded ("虚线圆头帽", Range(0, 1)) = 0
        _DashOffset ("虚线偏移（像素）", float) = 0

        // 内阴影（Inner Shadow）：形状描边内侧按 SDF 深度叠色
        _EnableInnerShadow ("启用内阴影", int) = 0
        [HDR] _InnerShadowColor ("内阴影颜色", Color) = (0, 0, 0, 1)
        _InnerShadowWidth ("内阴影宽度（像素）", float) = 0
        _InnerShadowSoftness ("内阴影柔和度", Range(0, 1)) = 0.5

        // 图案填充（Pattern）
        _PatternMode ("图案模式", int) = 0
        _PatternSize ("图案单元格（像素）", Vector) = (24, 24, 0, 0)
        _PatternGap ("图案留白（像素）", Vector) = (4, 4, 0, 0)
        _PatternAngle ("图案旋转（度）", float) = 0
        _PatternOffset ("图案偏移（像素）", Vector) = (0, 0, 0, 0)
        _PatternColor ("图案颜色", Color) = (1, 1, 1, 1)
        _PatternSoftness ("图案柔边（像素）", float) = 1
        _PatternFalloff ("图案衰减起止", Vector) = (0, 0, 0, 0)
        _PatternOrigin ("图案衰减原点", Vector) = (0.5, 0.5, 0, 0)
        _PatternSpeed ("图案流速", Vector) = (0, 0, 0, 0)
        _PatternOpacity ("图案不透明度", Range(0, 1)) = 1
        _PatternSource ("图块来源", float) = 0
        _PatternTex ("图块贴图", 2D) = "white" { }
        _PatternShape ("Shape 图块", int) = 1
        _PatternColorMode ("图案颜色模式", float) = 0
        _PatternGradient ("图案渐变", 2D) = "white" { }

        // 边缘辉光（Border Glow）
        _EnableBorderGlow ("启用边缘辉光", int) = 0
        [HDR] _BorderGlowColor ("边缘辉光颜色", Color) = (1, 1, 1, 1)
        _BorderGlowWidth ("辉光宽度（像素）", float) = 2
        _BorderGlowSoftness ("辉光羽化（像素）", float) = 8
        _BorderGlowAmbient ("环境光比例", Range(0, 1)) = 0
        _BorderGlowPosition ("指针位置（局部 0-1）", Vector) = (0.5, 0.5, 0, 0)
        _BorderGlowRadius ("跟随半径（像素）", float) = 100
        _BorderGlowFollow ("跟随强度", Range(0, 1)) = 0
        _BorderGlowIntensity ("辉光强度", Range(0, 1)) = 1
        _BorderGlowHover ("辉光悬停系数", Range(0, 1)) = 1

        // 指针聚光（Spotlight）
        _EnableSpotlight ("启用指针聚光", int) = 0
        [HDR] _SpotlightColor ("聚光颜色", Color) = (1, 1, 1, 1)
        _SpotlightRadius ("聚光半径（像素）", float) = 120
        _SpotlightSoftness ("聚光羽化", Range(0, 1)) = 0.6
        _SpotlightIntensity ("聚光强度", Range(0, 1)) = 0.35
        _SpotlightPosition ("聚光位置（局部 0-1）", Vector) = (0.5, 0.5, 0, 0)
        _SpotlightHover ("聚光悬停系数", Range(0, 1)) = 1

        // 点阵图案（Dot Matrix）
        _EnableDotMatrix ("启用点阵图案", int) = 0
        _DotPattern ("点阵图案", int) = 0
        _DotShape ("点形状", int) = 0
        _DotCell ("格子尺寸（像素）", float) = 18
        _DotRadius ("点半径比例", Range(0, 0.5)) = 0.32
        _DotColor ("点颜色", Color) = (1, 1, 1, 1)
        _DotIntensity ("点强度", Range(0, 1)) = 0.6
        _DotSpeed ("动画速度", float) = 1

        // 像素幕帘（Pixel Curtain）
        _EnablePixelCurtain ("启用像素幕帘", int) = 0
        _CurtainProgress ("幕帘进度", Range(0, 1)) = 1
        _CurtainCell ("格子尺寸（像素）", float) = 24
        _CurtainRandomness ("逐格随机度", Range(0, 1)) = 0.3
        _CurtainSoftness ("格子羽化", Range(0, 1)) = 0.08
        _CurtainDirection ("方向（0 左→右 / 1 右→左 / 2 下→上 / 3 上→下）", int) = 0

        // 地形等值线（Topographic）
        _EnableTopographic ("启用地形等值线", int) = 0
        _TopoScale ("噪声频率", float) = 3
        _TopoDensity ("层级密度", float) = 6
        _TopoLineWidth ("线宽", Range(0.001, 0.5)) = 0.05
        _TopoMajorEvery ("主线间隔", float) = 5
        _TopoColor ("线条颜色", Color) = (1, 1, 1, 1)
        _TopoIntensity ("强度", Range(0, 1)) = 0.6
        _TopoSpeed ("滚动速度", float) = 0.2
        _TopoFalloff ("中心衰减", Range(0, 1)) = 0


        // 墨团揭示（Ink Panel）
        _EnableInkPanel ("启用墨团揭示", int) = 0
        _InkProgress ("墨团进度", Range(0, 1)) = 1
        _InkOrigin ("墨团原点（局部 0-1）", Vector) = (0.5, 0.5, 0, 0)
        _InkSoftness ("墨团羽化", Range(0.001, 0.5)) = 0.08
        _InkRoughness ("墨团粗糙度", Range(0, 1)) = 0.35

        // 渐变（Gradient）扩展：屏幕空间 / 反向 / 自动流动
        _GradientSpace ("渐变空间（0 局部 / 1 屏幕）", int) = 0
        _GradientReverse ("渐变反向", int) = 0
        _GradientSpeed ("渐变速度", float) = 0

        // 背景模糊（Backdrop Blur，由 UIBackdropBlur 驱动）
        [Toggle] _EnableBackdropBlur ("启用背景模糊", int) = 0
        _BackdropTex ("背景模糊纹理", 2D) = "black" {}
        _GlassTint ("玻璃染色", Color) = (1, 1, 1, 1)
        _TintAmount ("染色比例", Range(0, 1)) = 0.6
        _Saturation ("饱和度", Range(0, 2)) = 1
        _Brightness ("亮度", Range(0, 2)) = 1
        _Noise ("噪点", Range(0, 0.2)) = 0.1
        _BackdropStrength ("背景模糊强度", Range(0, 1)) = 1

        // 进度裁剪（Clip / Progress）
        _ClipMode ("裁剪模式", int) = 0
        _ClipAmount ("裁剪比例", Range(0, 1)) = 1
        _ClipReverse ("反向裁剪", int) = 0
        _ClipSoftness ("裁剪柔和度（像素）", float) = 1

        _BlurType ("模糊类型", int) = 0
        _BlurIntensity ("模糊强度", Range(0, 1)) = 0

        _TransitionMode ("过渡模式", int) = 0
        _TransitionTex ("过渡纹理", 2D) = "white" {}
        _TransitionTex_ST ("过渡纹理ST", Vector) = (1, 1, 0, 0)
        _TransitionTexRotation ("过渡纹理旋转", Float) = 0
        _TransitionRate ("过渡进度", Range(0, 1)) = 0
        [HDR] _TransitionColor ("过渡颜色", Color) = (1, 1, 1, 1)
        _TransitionWidth ("过渡宽度", Range(0, 1)) = 0.1
        _TransitionSoftness ("过渡柔和度", Range(0, 1)) = 0.1
        _TransitionReverse ("反向过渡", int) = 0
        _TransitionTex_Speed ("过渡纹理速度", Vector) = (0, 0, 0, 0)
        _TransitionPatternReverse ("过渡模式反转", int) = 0
        _TransitionAutoPlaySpeed ("过渡自动播放速度", float) = 0
        _TransitionColorFilter ("过渡色滤镜", int) = 0
        _TransitionColorGlow ("过渡颜色发光", int) = 0
        _TransitionGradientTex ("过渡渐变纹理", 2D) = "white" {}
        _TransitionRange ("过渡范围", Vector) = (0, 1, 0, 0)
        [Toggle] _TransitionClamp ("夹过渡纹理", Float) = 1
        _TransitionTexClampPadding ("过渡图块夹边距（像素）", Range(0, 4)) = 1
        [Toggle] _TransitionUseUv0 ("过渡使用精灵 UV0", Float) = 1
        [Toggle] _TransitionKeepAspectRatio ("过渡保持纵横比", Float) = 0
        [Toggle] _TransitionScreenSpace ("过渡屏幕空间采样", Float) = 0

        // 阴影相关属性（用于控制投影/镜像阴影的颜色、衰减、采样与镜像行为）
        [HDR] _ShadowColor ("Shadow Color", Color) = (0,0,0,0.5)
        _ShadowBlurIntensity ("Shadow Decay Intensity", Range(0,100)) = 1
        _SamplingWidth ("Sampling Width", Float) = 1
        _SamplingScale ("Sampling Scale", Float) = 1
        _AllowOutOfBoundsShadow ("Allow Out Of Bounds Shadow", Float) = 1
        _ShadowScale ("Shadow Scale", Range(0.1, 4)) = 1
        _ShadowMode ("Shadow Mode", Int) = 0
        _ShadowMirrorDirection ("Shadow Mirror Direction", Int) = 0
        _ShadowMirrorScale ("Shadow Mirror Scale", Float) = 1
        _ShadowMirrorOffset ("Shadow Mirror Offset", Vector) = (0,0,0,0)
        _ShadowMirrorShowSource ("Shadow Mirror Show Source", Float) = 0
        _ShadowMirrorTintMix ("Shadow Mirror Tint Mix", Range(0,1)) = 0.5
        _ShadowColorFilter ("Shadow Color Filter", int) = 0
        _ShadowColorGlow ("Shadow Color Glow", int) = 0

        _BlobbyCrossTime ("水滴十字形状的动态时间参数", Float) = 0
        _SquircleTime ("方圆形形状的动态时间参数", Float) = 1
        _NTriangleRoundedTime ("N三角形圆角形状的动态时间参数", Float) = 0
        _NTriangleRoundedNumber ("N三角形圆角形状的边数", Float) = 0

        // -------------------- 色调滤镜（TONE） --------------------
        _ToneFilter ("色调滤镜", int) = 0
        _ToneIntensity ("色调滤镜强度", Range(0, 1)) = 1

        // -------------------- 独立颜色滤镜（COLOR FILTER） --------------------
        _ColorFilter ("颜色滤镜模式", int) = 0
        _ColorValue ("颜色滤镜值", Color) = (1, 1, 1, 1)
        _ColorIntensity ("颜色滤镜强度", Range(0, 1)) = 1
        _ColorGlow ("颜色滤镜发光", int) = 0

        // -------------------- 边缘效果（EDGE） --------------------
        _EdgeMode ("边缘效果模式", int) = 0
        _EdgeWidth ("边缘宽度", Range(0, 1)) = 0.5
        _EdgeColorFilter ("边缘颜色滤镜", int) = 4
        [HDR] _EdgeColor ("边缘颜色", Color) = (1, 1, 1, 1)
        _EdgeColorGlow ("边缘颜色发光", int) = 0
        _EdgeShinyRate ("边缘高光位置", Range(0, 1)) = 0.5
        _EdgeShinyWidth ("边缘高光宽度", Range(0, 1)) = 0.5
        _EdgeShinyAutoPlaySpeed ("边缘高光自动速度", Range(-5, 5)) = 1

        // -------------------- 采样增强（SAMPLING） --------------------
        _SamplingMode ("采样模式", int) = 0
        _SamplingIntensity ("采样强度", Range(0, 1)) = 0.5

        // -------------------- 目标模式（TARGET） --------------------
        _TargetMode ("目标模式", int) = 0
        _TargetColor ("目标颜色", Color) = (1, 1, 1, 1)
        _TargetRange ("目标范围", Range(0, 1)) = 0.1
        _TargetSoftness ("目标柔和度", Range(0, 1)) = 0.5

        // -------------------- 图案区域（PATTERN AREA） --------------------
        _PatternArea ("图案区域", int) = 0

        // -------------------- 渐变纹理（GRADIENT TEXTURE） --------------------
        [Toggle] _EnableGradientTex ("启用渐变纹理", int) = 0
        _GradientTex ("渐变纹理", 2D) = "white" {}
        _GradientOffset ("渐变偏移", Range(-1, 1)) = 0
        _GradientScale ("渐变缩放", Range(0.1, 5)) = 1

        // -------------------- 细节纹理（DETAIL FILTER） --------------------
        _DetailMode ("细节滤镜模式", int) = 0
        _DetailTex ("细节纹理", 2D) = "white" {}
        _DetailTex_ST ("细节纹理ST", Vector) = (1, 1, 0, 0)
        _DetailTex_Speed ("细节纹理速度", Vector) = (0, 0, 0, 0)
        _DetailIntensity ("细节强度", Range(0, 1)) = 1
        _DetailThreshold ("细节阈值", Vector) = (0, 1, 0, 0)
        [HDR] _DetailColor ("细节颜色", Color) = (1, 1, 1, 1)

        // -------------------- 混合模式（BLEND TYPE） --------------------
        _SrcBlend ("源混合", Float) = 5
        _DstBlend ("目标混合", Float) = 10

        _StencilComp ("模板比较", Float) = 8
        _Stencil ("模板ID", Float) = 0
        _StencilOp ("模板操作", Float) = 0
        _StencilWriteMask ("模板写入掩码", Float) = 255
        _StencilReadMask ("模板读取掩码", Float) = 255
        
        _ColorMask ("颜色掩码", Float) = 15
        
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("使用Alpha剪辑", Float) = 0
    }
    
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        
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
        Blend [_SrcBlend] [_DstBlend]
        ColorMask [_ColorMask]
        
        Pass
        {
            Name "Default"
            CGPROGRAM
            
            #pragma vertex vert
            #pragma fragment frag
            
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            #include "../../Base/2D_SDF.cginc"
            #include "../../Base/Common.cginc"
            
            // ============================================================
            // ReunionMovement 通用模块 (Common/)
            // 渐变 / 过渡 / 模糊 / 描边 / 形状 / 阴影
            // ============================================================
            #include "../../Common/RM_SDFShapes.cginc"
            #include "../../Common/RM_Gradient.cginc"
            
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            // 全局质量档：GearImageExQuality 通过 Shader.EnableKeyword 控制，必须是全局 multi_compile（local 只对单个材质生效）。
            #pragma multi_compile _ GEAR_UI_LITE GEAR_UI_STANDARD

            // 形状与描边原先也是 multi_compile（13 形状 × 4 描边 = 52 倍变体膨胀）。
            // 改为运行时分支后，ImageEx 只剩下面这两轴变体（4 个），
            // 而每个变体装下全部形状与特效代码 —— 实测总体积小于改造前，
            // 且形状/描边/所有特效都能在运行时自由切换（不再受打包裁剪影响）。
            //
            // 其余特效（渐变/过渡/模糊/色调/颜色滤镜/边缘/采样/目标/细节）同样改为
            // 各模块内的 uniform 运行时分支，不再声明关键字：
            // shader_feature 变体在打包时会因「构建期无材质启用该关键字」被整体裁剪，
            // 导致 Player 中运行时 EnableKeyword 静默失效（编辑器正常、真机没效果）。
            #pragma shader_feature_local _ DASHED_OUTLINE_STATIC
            #pragma shader_feature_local _ TRANSITION_CLAMP_STATIC
            #pragma shader_feature_local _ TRANSITION_UV_EFFECT_STATIC

            struct appdata_t
            {
                float4 vertex: POSITION;
                float4 color: COLOR;
                float2 texcoord: TEXCOORD0;
                float2 uv1: TEXCOORD1;
                float2 size: TEXCOORD2;
                float4 tangent: TANGENT; // tangent.w 标记阴影顶点
                
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            
            struct v2f
            {
                float4 vertex: SV_POSITION;
                fixed4 color: COLOR;
                float2 texcoord: TEXCOORD0;
                float4 shapeData: TEXCOORD1;
                float2 effectsUv: TEXCOORD2;
                float4 worldPosition : TEXCOORD3;
                fixed isShadowVertexFlag : TEXCOORD4; // tangent.w 阴影顶点标记
                float quadAspect : TEXCOORD5; // 四边形宽高比，用于过渡纹理的各向同性旋转
                float4 transitionScreen : TEXCOORD6; // 屏幕空间采样基底：中心(px).xy、面板屏幕高度(px).z
                float4 transitionAxes : TEXCOORD7;   // 屏幕空间采样基底：面板在屏幕上的 X/Y 单位轴向
                float4 screenPos : TEXCOORD8;        // 背景模糊采样用屏幕坐标
                float2 size : TEXCOORD9;             // 本地绘制尺寸（软遮罩/无形状路径使用）
                
                UNITY_VERTEX_OUTPUT_STEREO
            };
            
            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _MainTex_TexelSize;
            float4 _TextureSampleAdd;
            fixed4 _TextureSize;
            float4 _ClipRect;
            half _PixelWorldScale;
            half _ShapeRotation;
            half _ConstrainRotation;
            half _FlipHorizontal;
            half _FlipVertical;
            half _ShapeSoftness;
            half _Dither;
            half4 _GearMaskRect;
            half _GearMaskRadius;
            half _GearMaskSoftness;
            half _GearMaskInvert;
            half _GearMaskEnabled;
            half _GearMaskShape;
            half4 _GearMask2Rect;
            half _GearMask2Radius;
            half _GearMask2Softness;
            half _GearMask2Invert;
            half _GearMask2Enabled;
            half _GearMask2Shape;

            // 注：形状参数 (RectangleCornerRadius, CircleRadius 等) 已在 RM_SDFShapes.cginc 中声明
            // 注：渐变参数 (GradientColor0-7 等) 已在 RM_Gradient.cginc 中声明
            
            // ============================================================
            // 别名映射：将旧函数名映射到 Common 模块的 RM_* 版本
            // ============================================================
            #define rectangleScene       RM_RectangleScene
            #define circleScene          RM_CircleScene
            #define triangleScene        RM_TriangleScene
            #define pentagonScene        RM_PentagonScene
            #define hexagonScene         RM_HexagonScene
            #define chamferBoxScene      RM_ChamferBoxScene
            #define quadrilateralScene  RM_QuadrilateralScene
            #define nStarPolygonScene    RM_NStarPolygonScene
            #define heartScene           RM_HeartScene
            #define blobbyCrossScene     RM_BlobbyCrossScene
            #define squircleScene        RM_SquircleScene
            #define nTriangleRoundedScene RM_NTriangleRoundedScene
            #define computeSdfMask(sdf, ps)  RM_ComputeSdfMask(sdf, ps, _StrokeWidth, _OutlineWidth)
            #define ComputeSdfData(IN, sdf, ps) RM_ComputeSdfData(IN.shapeData, _FalloffDistance, sdf, ps)
            #define generateDashedEffect(IN, t, ar, st) RM_GenerateDashedEffect(IN.shapeData, t, ar, st)
            #define ApplyGradientColor(c, uv, aspect, screenPos) RM_ApplyGradientColor(c, uv, aspect, screenPos)
            #define ApplyBlur(uv)               RM_ApplyBlur(uv)
            #define ApplyOutlinedSdf(c, IN, sdf, ps) RM_ApplyOutlinedSdf(c, IN.shapeData, sdf, ps)
            #define apply_transition_filter(c, a, uv, ef)  RM_ApplyTransitionFilter(c, a, uv, ef)
            #define transition_alpha(uv, aspect) RM_TransitionAlpha(uv, aspect)
            #define move_transition_filter(m, a) RM_MoveTransitionFilter(m, a)
            #define transition_rate()            RM_TransitionRate()
            #define apply_color_filter(m, c, f, i, g) RM_ApplyColorFilter(m, c, f, i, g)

            // -------------------- 过渡（TRANSITION） --------------------
            #include "../../Common/RM_Transition.cginc"
            // -------------------- 模糊（BLUR） --------------------
            #include "../../Common/RM_Blur.cginc"
            // -------------------- 描边（OUTLINE） --------------------
            #include "../../Common/RM_Outline.cginc"
            // -------------------- 内阴影（INNER SHADOW） --------------------
            #include "../../Common/RM_InnerShadow.cginc"
            // -------------------- 图案填充（PATTERN） --------------------
            #include "../../Common/RM_Pattern.cginc"
            // -------------------- 边缘辉光（BORDER GLOW） --------------------
            #include "../../Common/RM_BorderGlow.cginc"
            // -------------------- 指针聚光（SPOTLIGHT） --------------------
            #include "../../Common/RM_Spotlight.cginc"
            // -------------------- 点阵图案（DOT MATRIX） --------------------
            #include "../../Common/RM_DotMatrix.cginc"
            // -------------------- 像素幕帘（PIXEL CURTAIN） --------------------
            #include "../../Common/RM_PixelCurtain.cginc"
            // -------------------- 地形等值线（TOPOGRAPHIC） --------------------
            #include "../../Common/RM_Topographic.cginc"
            // -------------------- 墨团揭示（INK PANEL） --------------------
            #include "../../Common/RM_InkPanel.cginc"
            // -------------------- 背景模糊（BACKDROP） --------------------
            #include "../../Common/RM_Backdrop.cginc"
            // -------------------- 进度裁剪（CLIP / PROGRESS） --------------------
            #include "../../Common/RM_Clip.cginc"
            // -------------------- 阴影（SHADOW） --------------------
            #include "../../Common/RM_Shadow.cginc"
            // -------------------- 色调滤镜（TONE） --------------------
            #include "../../Common/RM_ToneFilter.cginc"
            // -------------------- 独立颜色滤镜（COLOR FILTER） --------------------
            #include "../../Common/RM_ColorFilter.cginc"
            // -------------------- 边缘效果（EDGE） --------------------
            #include "../../Common/RM_Edge.cginc"
            // -------------------- 采样增强（SAMPLING） --------------------
            #include "../../Common/RM_Sampling.cginc"
            // -------------------- 目标模式（TARGET） --------------------
            #include "../../Common/RM_Target.cginc"
            // -------------------- 细节纹理（DETAIL） --------------------
            #include "../../Common/RM_Detail.cginc"
            // -------------------- 涟漪（RIPPLE） --------------------
            #include "../../Common/RM_Ripple.cginc"
            // -------------------- 形状操作数（OPERAND） --------------------
            #include "../../Common/RM_Operand.cginc"

            //顶点着色器

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(v.vertex);
                OUT.texcoord = v.texcoord;
                OUT.effectsUv = v.uv1;
                OUT.size = v.size;
                
                // 将翻转应用到纹理 UV 与 effects UV，确保采样与过渡在水平/垂直翻转时表现正确
                // _FlipHorizontal/_FlipVertical 由 ImageEx 组件以 0/1 的形式设置
                OUT.texcoord.x = lerp(OUT.texcoord.x, 1 - OUT.texcoord.x, _FlipHorizontal);
                OUT.texcoord.y = lerp(OUT.texcoord.y, 1 - OUT.texcoord.y, _FlipVertical);
                OUT.effectsUv.x = lerp(OUT.effectsUv.x, 1 - OUT.effectsUv.x, _FlipHorizontal);
                OUT.effectsUv.y = lerp(OUT.effectsUv.y, 1 - OUT.effectsUv.y, _FlipVertical);
                
                float2 size = float2(v.size.x + _FalloffDistance, v.size.y + _FalloffDistance);
                float shapeRotation = radians(_ShapeRotation);
                size = _ConstrainRotation > 0.0 && frac(abs(shapeRotation) / 3.14159) > 0.1? float2(size.y, size.x) : size;
                
                // uv1 在网格侧被插入 0.001 边距(ImageHelper.AddQuad)，回填成 [0,1] 后
                // 形状 SDF 才能采到圆角帽顶/圆形极点，否则胶囊帽顶超出采样范围被裁成平头
                // 阴影顶点：UV0 是外扩 quad 的 0..1；用材质 uniform 还原到
                // 可超出 0..1 的形状坐标，绕开 Canvas 对顶点 UV 的 clamp。
                float2 shapeUvRaw = (v.uv1 - 0.001) / 0.998;
                float2 shapeUv = _ConstrainRotation > 0 ? shapeUvRaw : shapeUvRaw * size;
                shapeUv = rotateUV(shapeUv, shapeRotation, _ConstrainRotation > 0? float2(0.5, 0.5) : size * 0.5);
                shapeUv*= _ConstrainRotation > 0.0? size : 1.0;
                
                // 在形状数据上应用翻转（shapeUv 在像素空间中），确保程序化形状的 SDF 计算也考虑翻转
                // _FlipHorizontal/_FlipVertical 由 ImageEx 组件以 0/1 的形式设置
                shapeUv.x = lerp(shapeUv.x, abs(size.x - shapeUv.x), _FlipHorizontal);
                shapeUv.y = lerp(shapeUv.y, abs(size.y - shapeUv.y), _FlipVertical);
                
                OUT.shapeData = float4(shapeUv.x, shapeUv.y, size.x, size.y);
                
                // 对形状数据应用翻转（shapeUv 以像素空间表示），以确保程序化形状的 SDF 考虑翻转
                OUT.shapeData.x = lerp(OUT.shapeData.x, OUT.shapeData.z - OUT.shapeData.x, _FlipHorizontal);
                OUT.shapeData.y = lerp(OUT.shapeData.y, OUT.shapeData.w - OUT.shapeData.y, _FlipVertical);
                
                #ifdef UNITY_HALF_TEXEL_OFFSET
                    OUT.vertex.xy += (_ScreenParams.zw - 1.0) * float2(-1.0, 1.0);
                #endif
                OUT.isShadowVertexFlag = v.tangent.w;
                OUT.quadAspect = max(v.size.x, 1e-4) / max(v.size.y, 1e-4);

                // 过渡纹理屏幕空间采样的基底：面板在屏幕上的中心 / 轴向 / 高度（像素）。
                // 用它构造“贴合面板、但不吃透视”的刚性 2D 坐标系：
                // 图案随面板移动、旋转、缩放，但不会被斜视拉成椭圆。
                OUT.transitionScreen = float4(0, 0, 1, 0);
                OUT.transitionAxes = float4(1, 0, 0, 1);

                // 屏幕空间过渡基底只在启用时计算：3 次 ClipPos + 归一化对普通 UI 是纯浪费。
                if (_TransitionScreenSpace > 0.5)
                {
                float2 quadNorm = (v.uv1 - 0.001) / 0.998;
                float3 quadCenterLocal = (abs(v.size.x) + abs(v.size.y) < 1e-6)
                    ? float3(0, 0, 0)
                    : v.vertex.xyz - float3((quadNorm - 0.5) * v.size, 0.0);
                float3 halfX = float3(max(v.size.x, 1.0) * 0.5, 0, 0);
                float3 halfY = float3(0, max(v.size.y, 1.0) * 0.5, 0);

                float4 cClip = UnityObjectToClipPos(quadCenterLocal);
                float4 xClip = UnityObjectToClipPos(quadCenterLocal + halfX);
                float4 yClip = UnityObjectToClipPos(quadCenterLocal + halfY);
                float3 cNdc = cClip.xyz / max(cClip.w, 1e-5);
                float3 xNdc = xClip.xyz / max(xClip.w, 1e-5);
                float3 yNdc = yClip.xyz / max(yClip.w, 1e-5);
                float2 cPx = RM_TransitionNdcToPixel(cNdc.xy);
                float2 xPx = RM_TransitionNdcToPixel(xNdc.xy) - cPx;
                float2 yPx = RM_TransitionNdcToPixel(yNdc.xy) - cPx;

                float2 ex = normalize(xPx + float2(1e-5, 0));
                float2 eyRaw = yPx / max(length(yPx), 1e-5);
                float2 eyOrtho = eyRaw - dot(eyRaw, ex) * ex;
                float2 ey = length(eyOrtho) > 1e-5 ? normalize(eyOrtho) : float2(0, 1);
                OUT.transitionScreen = float4(cPx, max(length(yPx) * 2.0, 1.0), 0);
                OUT.transitionAxes = float4(ex, ey);
                }
                OUT.screenPos = ComputeScreenPos(OUT.vertex);

                OUT.color = v.color * _Color;

                return OUT;
            }
            
            //片元着色器
            float RM_GearSoftMaskAlpha(float2 maskPoint, half4 maskRect, half radius, half softness,
                half invert, half shape)
            {
                float2 maskMin = maskRect.xy;
                float2 maskMax = maskRect.zw;
                float2 center = (maskMin + maskMax) * 0.5;
                float2 halfExtent = max((maskMax - maskMin) * 0.5, 0.0);
                float r = min(max(radius, 0.0), min(halfExtent.x, halfExtent.y));
                float d;
                if (shape > 0.5)
                {
                    d = length(maskPoint - center) - min(halfExtent.x, halfExtent.y);
                }
                else
                {
                    float2 q = abs(maskPoint - center) - halfExtent + r;
                    d = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
                }

                float maskAlpha = saturate(0.5 - d / max(softness, 0.001));
                return invert > 0.5 ? 1.0 - maskAlpha : maskAlpha;
            }

            fixed4 frag(v2f IN): SV_Target
            {
                // Prepare UVs/transition info before deciding shadow or main fragment so shadow can follow transitions.
                // 在决定使用阴影分支或主图分支之前，准备 UV 与过渡信息，以便阴影能跟随过渡状态
                half4 color = IN.color;
                half2 texcoord = IN.texcoord;
                float2 effectsUv = IN.effectsUv;
                float2 transitionBaseUv = texcoord;
                #if TRANSITION_UV_EFFECT_STATIC
                    transitionBaseUv = effectsUv;
                #else
                    transitionBaseUv = (_TransitionUseUv0 > 0.5) ? texcoord : effectsUv;
                #endif
                float2 transitionUv = transitionBaseUv;
                float2 transitionFilterUv = transitionBaseUv;

                // 过渡 UV 的像素宽高比：用屏幕空间导数算，
                // 相机任意视角 / 过渡纹理任意旋转角度下，点阵都按正方像素采样，不会被拉长
                float transitionAspect = 1.0;
                // 没有过渡时不要付 ddx/ddy 的导数成本；绝大多数 UI 实例走这条路径。
                if (_TransitionMode != 0)
                {
                    transitionAspect = RM_TransitionUvAspect(transitionBaseUv, IN.quadAspect);
                }

                // 屏幕空间采样：图案贴合面板（中心 / 轴向 / 高度），但不跟随 3D 平面的透视。
                // 摄像机任意角度、纹理任意旋转角度都保持正常比例，同时随面板一起移动/旋转/缩放。
                if (_TransitionMode != 0 && _TransitionScreenSpace > 0.5)
                {
                    const float2 dPx = IN.vertex.xy - IN.transitionScreen.xy;
                    const float hPx = max(IN.transitionScreen.z, 1.0);
                    transitionUv = float2(dot(dPx, IN.transitionAxes.xy), dot(dPx, IN.transitionAxes.zw)) / hPx + 0.5;
                    transitionFilterUv = transitionUv;
                    transitionAspect = 1.0;
                }

                // 过渡逻辑（计算 transAlpha，并为 Melt/Burn 模式允许移动 UV）
                float transAlpha = 1;
                if (_TransitionMode != 0)
                {
                    if (_TransitionMode == 8) // Pattern
                    {
                        const half scale = lerp(100, 1, _TransitionWidth);
                        const half2 time = half2(-transition_rate() * 2, 0);
                        transitionUv = RM_RotateTransitionUV(transitionUv, transitionAspect);
                        transitionFilterUv = transitionUv;
                        // Pattern 恒按正方形纹素采样：任意旋转角度、任意矩形宽高比都不会把图案拉长
                        const float4 patternST = RM_TransitionScaleOffset(transitionAspect, 1);
                        transitionUv = transitionUv * patternST.xy * scale + patternST.zw + time;
                        transAlpha = tex2D(_TransitionTex, transitionUv).a;
                        transAlpha = _TransitionReverse ? 1 - transAlpha : transAlpha;
                    }
                    else
                    {
                        transAlpha = transition_alpha(transitionUv, transitionAspect);
                    }

                    // Move UVs for Melt/Burn
                    float4 uvMask = float4(0, 0, 1, 1); // Simplified mask for full rect
                    texcoord += move_transition_filter(uvMask, transAlpha);
                }

                // 检测是否为阴影顶点，并使用单独逻辑渲染阴影（仍包含过渡处理）
                // 使用 tangent.w 标记检测阴影顶点，避免黑色 Tint 导致误判
                if (IN.isShadowVertexFlag > 0.5)
                {
                    half4 shadowResult = RM_RenderShadow(IN.shapeData, _FalloffDistance, _StrokeWidth, _OutlineWidth, texcoord, transAlpha, transitionFilterUv, IN.color.a);

                    // 形状路径下的阴影也跟随进度裁剪；纯贴图路径没有形状尺寸，跳过
                    if (_DrawShape != 0)
                    {
                        float2 shadowSize = max(float2(IN.shapeData.z, IN.shapeData.w), 1.0);
                        float2 shadowUv = float2(IN.shapeData.x, IN.shapeData.y) / shadowSize;
                        shadowResult.a *= RM_GetClipMask(shadowUv, shadowSize, shadowSize.x / shadowSize.y);
                    }

                    return shadowResult;
                }

                // 涟漪：先扰动采样 UV，环颜色在 SDF/裁剪之后再加
                half rippleRing = 0;
                #if !defined(GEAR_UI_LITE)
                    rippleRing = RM_ApplyRippleUV(texcoord);
                #endif

                // 统一采样入口：采样模式（Pixelation/RGB Shift/Edge）优先，其次模糊（Blur），否则直接采样
                if (_SamplingMode != 0)
                {
                    color = RM_ApplySampling(texcoord) * color;
                }
                else if (_BlurType != 0)
                {
                    color = ApplyBlur(texcoord) * color;
                }
                else
                {
                    color = (tex2D(_MainTex, texcoord) + _TextureSampleAdd) * color;
                }

                // 继续主片元路径：先对主纹理进行可选模糊采样（ApplyBlur），然后按功能模块（渐变、SDF、描边、过渡）依次处理颜色与 alpha
                // 保留原始的基础采样颜色
                fixed4 baseSample = (tex2D(_MainTex, texcoord) + _TextureSampleAdd) * IN.color;
                // 只取贴图/纹理本身的 alpha（不含 Graphic tint），用于背景模糊在贴图洞处保持透明
                float sourceAlpha = (tex2D(_MainTex, texcoord) + _TextureSampleAdd).a;

                // 计算边缘因子（在渐变之前，基于原始纹理 alpha 做 12 方向邻域检测）
                float edgeFactor = 0;
                if (_EdgeMode != 0)
                {
                    edgeFactor = RM_ComputeEdgeFactor(texcoord, _EdgeWidth);
                }

                ApplyGradientColor(color, effectsUv, IN.quadAspect, IN.vertex.xy);

                // 图案填充：在渐变之后、形状遮罩之前叠色，最终仍由 SDF alpha 裁形
                #if !defined(GEAR_UI_LITE)
                    RM_ApplyPattern(color, IN.shapeData, texcoord, IN.quadAspect, baseSample.a);
                #endif

                // 背景模糊：保留形状/圆角/描边，只把填充替换成抓屏模糊结果
                RM_ApplyBackdrop(color, IN.screenPos.xy / max(IN.screenPos.w, 1e-5), sourceAlpha);

                // 应用色调滤镜（Tone Filter）：灰度化 / 怀旧 / 负片 / 复古 / 色调分离
                color = RM_ApplyToneFilter(color);

                float borderGlowSdf = 0;
                if (_DrawShape != 0) // 原 RECTANGLE || CIRCLE || ... 分支：_DrawShape != 0 走 SDF 形状
                {
                    float sdfData;
                    float pixelScale;
                    ComputeSdfData(IN, sdfData, pixelScale);
                    // 形状软边：把 SDF 的像素尺度压低，羽化几何边缘（1 为原始硬边）
                    pixelScale = max(pixelScale / max(_ShapeSoftness, 0.001), 1e-5);
                    borderGlowSdf = sdfData;

                    // 四种描边状态（对齐 C# 的 strokeState 判定），逐一还原原语义：
                    //   有点有轮 → OUTLINED_STROKE；只有点 → STROKE；
                    //   只有轮 → OUTLINED（由 ApplyOutlinedSdf 内部处理）；都没有 → 直接 SDF 采样
                    if (_StrokeWidth > 0 && _OutlineWidth <= 0) // 原 STROKE
                    {
                        float sdf = sampleSdfStrip(sdfData, _StrokeWidth + _OutlineWidth, pixelScale);
                        color.a *= sdf;
                    }
                    else if (_StrokeWidth <= 0 && _OutlineWidth <= 0) // 原「无描边无轮廓」
                    {
                        float sdf = sampleSdf(sdfData, pixelScale);
                        color.a *= sdf;
                    }

                    ApplyOutlinedSdf(color, IN, sdfData, pixelScale);

                    if (_StrokeWidth > 0 && _OutlineWidth > 0) // 原 OUTLINED_STROKE
                    {
                        half4 outlineTint = RM_OutlineTint(IN.shapeData, color);
                        float alpha = sampleSdfStrip(sdfData, _OutlineWidth + _StrokeWidth, pixelScale);
                        float lerpFac = sampleSdfStrip(sdfData + _OutlineWidth, _StrokeWidth + _FalloffDistance, pixelScale);
                        lerpFac = clamp(lerpFac, 0, 1);
                        color = half4(lerp(outlineTint.rgb, color.rgb, lerpFac), lerp(outlineTint.a * color.a, color.a, lerpFac));
                        color.a *= alpha;
                    }

                    // 内阴影：放在描边之后、过渡之前，避免被描边覆盖，也跟随过渡遮罩
                    RM_ApplyInnerShadow(color, IN.shapeData, _FalloffDistance);
                }

                // 形状操作数：Union / Subtract；只改 alpha，颜色沿用主图
                if (_GearOperandEnabled > 0.5)
                    RM_ApplyOperand(color, texcoord, IN.color.a);

                // 应用过渡过滤器
                if (_TransitionMode != 0)
                {
                    // transAlpha 和 transitionFilterUv 已在前面计算，可在此处使用
                    color = apply_transition_filter(color, transAlpha, transitionFilterUv, edgeFactor);
                }

                if (_DrawShape == 0) // 无形状时走纹理描边（原 !RECTANGLE && !CIRCLE && ... 分支）
                {
                    if (_OutlineWidth > 0 || _StrokeWidth > 0) // 原 OUTLINED || STROKE || OUTLINED_STROKE
                    {
                        float width = _OutlineWidth;

                        if (_StrokeWidth > 0) // 原 STROKE || OUTLINED_STROKE
                        {
                            width += _StrokeWidth;
                        }

                        if (width > 0)
                        {
                            float2 d = _MainTex_TexelSize.xy * width;
                            
                            half a00 = (tex2D(_MainTex, texcoord + float2(-d.x, -d.y)) + _TextureSampleAdd).a;
                            half a01 = (tex2D(_MainTex, texcoord + float2(-d.x, 0.0)) + _TextureSampleAdd).a;
                            half a02 = (tex2D(_MainTex, texcoord + float2(-d.x, +d.y)) + _TextureSampleAdd).a;
                            half a10 = (tex2D(_MainTex, texcoord + float2(0.0, -d.y)) + _TextureSampleAdd).a;
                            half a12 = (tex2D(_MainTex, texcoord + float2(0.0, +d.y)) + _TextureSampleAdd).a;
                            half a20 = (tex2D(_MainTex, texcoord + float2(+d.x, -d.y)) + _TextureSampleAdd).a;
                            half a21 = (tex2D(_MainTex, texcoord + float2(+d.x, 0.0)) + _TextureSampleAdd).a;
                            half a22 = (tex2D(_MainTex, texcoord + float2(+d.x, +d.y)) + _TextureSampleAdd).a;

                            half sobel_h = a00 * -1.0 + a01 * -2.0 + a02 * -1.0 + a20 * 1.0 + a21 * 2.0 + a22 * 1.0;
                            half sobel_v = a00 * -1.0 + a10 * -2.0 + a20 * -1.0 + a02 * 1.0 + a12 * 2.0 + a22 * 1.0;

                            half sobel = sqrt(sobel_h * sobel_h + sobel_v * sobel_v);
                            sobel = saturate(sobel);

                            // 原有描边逻辑（STROKE = 有笔宽且无轮廓宽）
                            if (_StrokeWidth > 0 && _OutlineWidth <= 0)
                            {
                                color.a = sobel * _OutlineColor.a * IN.color.a;
                            }
                            else
                            {
                                color.rgb = lerp(color.rgb, _OutlineColor.rgb, sobel);
                                color.a = max(color.a, sobel * _OutlineColor.a * IN.color.a);
                            }
                        }
                        else if (_StrokeWidth > 0 && _OutlineWidth <= 0) // 原 STROKE 的 else 分支
                        {
                            color.a = 0;
                        }
                    }
                }

                // 进度裁剪：形状路径用 SDF 归一化坐标，纯贴图路径用 UV（尺寸取贴图尺寸）
                {
                    float2 clipSize;
                    float2 clipUv;
                    if (_DrawShape != 0)
                    {
                        clipSize = max(float2(IN.shapeData.z, IN.shapeData.w), 1.0);
                        clipUv = float2(IN.shapeData.x, IN.shapeData.y) / clipSize;
                    }
                    else
                    {
                        clipUv = texcoord;
                        clipSize = max(_MainTex_TexelSize.zw, 1.0);
                    }
                    color.a *= RM_GetClipMask(clipUv, clipSize, clipSize.x / clipSize.y);
                }

                // 涟漪颜色：在 SDF/裁剪之后，只加色不改 alpha
                #if !defined(GEAR_UI_LITE)
                    RM_ApplyRippleColor(color, rippleRing);
                #endif

                // 边缘辉光：在形状/过渡/裁剪之后叠加，不改变 alpha
                #if !defined(GEAR_UI_LITE)
                    RM_ApplyBorderGlow(color, IN.shapeData, texcoord, borderGlowSdf, _FalloffDistance);
                #endif

                #ifdef UNITY_UI_CLIP_RECT
                    color.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                // 应用独立颜色滤镜（Color Filter）：乘法 / 加法 / 减法 / 替换 / HSV 偏移 / 对比度
                if (_ColorFilter != 0)
                {
                    color = RM_ApplyStandaloneColorFilter(color);
                }

                // 应用边缘效果（Edge Mode）：普通边缘发光 / 旋转高光边缘
                if (_EdgeMode != 0)
                {
                    color = RM_ApplyEdge(color, edgeFactor, effectsUv, IN.quadAspect);
                }

                // 应用细节纹理滤镜（Detail Filter）
                color = RM_ApplyDetailFilter(color, effectsUv);

                // 应用目标模式（Target Mode）：基于色相/亮度的目标颜色过滤
                if (_TargetMode != 0)
                {
                    // 目标匹配使用最终可见颜色（已叠加渐变/图案/色调/颜色滤镜），
                    // 而不是原始贴图采样，避免“看到的是 A、按 B 匹配”。
                    half targetRate = RM_GetTargetRate(color.rgb);
                    color = RM_ApplyTarget(color, baseSample, targetRate);
                }

                // 软遮罩：最近父级 + 外层父级（最多两层），支持圆角矩形/圆形
                if (_GearMaskEnabled > 0.5 || _GearMask2Enabled > 0.5)
                {
                    float2 maskPoint = _DrawShape != 0 ? IN.shapeData.xy : IN.texcoord * IN.size;
                    if (_GearMaskEnabled > 0.5)
                        color.a *= RM_GearSoftMaskAlpha(maskPoint, _GearMaskRect, _GearMaskRadius,
                            _GearMaskSoftness, _GearMaskInvert, _GearMaskShape);
                    if (_GearMask2Enabled > 0.5)
                        color.a *= RM_GearSoftMaskAlpha(maskPoint, _GearMask2Rect, _GearMask2Radius,
                            _GearMask2Softness, _GearMask2Invert, _GearMask2Shape);
                }

                // 像素幕帘：只乘 alpha，最后一步再叠（与软遮罩/裁剪可组合）
                #if !defined(GEAR_UI_LITE)
                    RM_ApplyPixelCurtain(color, IN.shapeData, texcoord, IN.size);
                #endif

                // 地形等值线：在 alpha 之后加色，被幕帘遮住的格子不会发光
                #if !defined(GEAR_UI_LITE) && !defined(GEAR_UI_STANDARD)
                    RM_ApplyTopographic(color, IN.shapeData, texcoord, IN.size);
                #endif

                // 墨团揭示：最后乘 alpha，可与其上的加色效果共存
                #if !defined(GEAR_UI_LITE) && !defined(GEAR_UI_STANDARD)
                    RM_ApplyInkPanel(color, IN.shapeData, texcoord, IN.size);
                #endif



                // 指针聚光：软遮罩之后、抖动之前；只加色不改 alpha
                #if !defined(GEAR_UI_LITE)
                    RM_ApplySpotlight(color, IN.shapeData, texcoord, IN.size);
                #endif

                // 点阵图案：同样只加色，可与聚光/图案叠加
                #if !defined(GEAR_UI_LITE) && !defined(GEAR_UI_STANDARD)
                    RM_ApplyDotMatrix(color, IN.shapeData, texcoord, IN.size);
                #endif

                // 抖动弹：打散 8bit 色带，1 像素级、无纹理
                if (_Dither > 0.5)
                {
                    float ditherNoise = frac(sin(dot(IN.worldPosition.xy, float2(12.9898, 78.233))) * 43758.5453);
                    color.rgb += (ditherNoise - 0.5) / 255.0;
                }

                #ifdef UNITY_UI_ALPHACLIP
                    clip(color.a - 0.001);
                #endif

                return fixed4(color);
            }
            ENDCG
        }
    }
    CustomEditor "Gear.EditorTools.ImageExtensions.ImageShaderGUI"
}