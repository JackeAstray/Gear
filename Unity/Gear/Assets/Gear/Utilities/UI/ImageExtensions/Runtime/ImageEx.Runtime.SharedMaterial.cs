using System;
using UnityEngine;

namespace Gear.Utilities.UI.ImageExtensions
{
    public partial class ImageEx
    {
        /// <summary>
        /// 材质脏区：动画每帧只改少量 uniform 时，只重写对应分组，
        /// 避免整份材质 ~200 次 Set 调用与 Pooled 探针材质重建。
        /// </summary>
        [Flags]
        private enum MaterialDirtyGroup
        {
            None = 0,
            CustomTime = 1 << 0,
            TransitionRate = 1 << 1,
            ToneIntensity = 1 << 2,
            ColorIntensity = 1 << 3,
            BlurIntensity = 1 << 4,
            SamplingIntensity = 1 << 5,
            EdgeWidth = 1 << 6,
            DetailIntensity = 1 << 7,
            GradientOffset = 1 << 8,
            Gradient = 1 << 9,
            SpotlightHover = 1 << 10,
            SpotlightPosition = 1 << 11,
            BorderGlowHover = 1 << 12,
            BorderGlowPosition = 1 << 13,
            GradientRotation = 1 << 14,
            InkProgress = 1 << 15,
            CurtainProgress = 1 << 16,
            ClipAmount = 1 << 17,
            All = 0x7FFFFFFF,
        }

        private MaterialDirtyGroup m_dirtyGroups = MaterialDirtyGroup.All;
        private Material m_lastBaseMaterial;
        private Material m_lastMaterial;
        private Material m_cachedPooledMaterial;
        private Material m_cachedPooledTemplate;
        private float m_lastGradientRotation;

        /// <summary>
        /// 所有常规 setter 走这里：标记整份材质需要重写。
        /// </summary>
        public override void SetMaterialDirty()
        {
            m_dirtyGroups = MaterialDirtyGroup.All;
            base.SetMaterialDirty();
        }

        /// <summary>
        /// 请求 CanvasRenderer 重新绑定材质，保留已经排队的样式更新。
        /// 仅在 ImageEx 样式和模板材质内容均未变化时使用。模板内容改变后请调用 SetMaterialDirty。
        /// </summary>
        public void RefreshRendererMaterial() => base.SetMaterialDirty();

        /// <summary>
        /// 动画热路径走这里：只标记受影响的分组，不触发整份 uniform 重写。
        /// </summary>
        private void MarkMaterialDirty(MaterialDirtyGroup group)
        {
            m_dirtyGroups |= group;
            base.SetMaterialDirty();
        }


        /// <summary>
        /// 动画热路径：只重写被标记的分组，其余 uniform 保持当前材质里的值。
        /// <para>只有明确知道“这一帧只改了这些字段”的 setter 才允许调用。</para>
        /// </summary>
        private void WriteAnimatedUniforms(Material mat, MaterialDirtyGroup groups)
        {
            if (mat == null) return;

            if ((groups & MaterialDirtyGroup.CustomTime) != 0)
                mat.SetFloat(customTime_Sp, customTime);

            if ((groups & MaterialDirtyGroup.TransitionRate) != 0)
                mat.SetFloat(transitionRate_Sp, transitionRate);

            if ((groups & MaterialDirtyGroup.ToneIntensity) != 0)
                mat.SetFloat(toneIntensity_Sp, m_ToneIntensity);

            if ((groups & MaterialDirtyGroup.ColorIntensity) != 0)
                mat.SetFloat(colorIntensity_Sp, m_ColorIntensity);

            if ((groups & MaterialDirtyGroup.BlurIntensity) != 0)
                mat.SetFloat(blurIntensity_Sp, blurIntensity);

            if ((groups & MaterialDirtyGroup.SamplingIntensity) != 0)
                mat.SetFloat(samplingIntensity_Sp, m_SamplingIntensity);

            if ((groups & MaterialDirtyGroup.EdgeWidth) != 0)
                mat.SetFloat(edgeWidth_Sp, m_EdgeWidth);

            if ((groups & MaterialDirtyGroup.DetailIntensity) != 0)
                mat.SetFloat(detailIntensity_Sp, m_DetailIntensity);

            if ((groups & MaterialDirtyGroup.GradientOffset) != 0)
                mat.SetFloat(gradientOffset_Sp, m_GradientOffset);

            if ((groups & MaterialDirtyGroup.SpotlightHover) != 0)
                mat.SetFloat(spotlightHover_Sp, spotlightHover);

            if ((groups & MaterialDirtyGroup.SpotlightPosition) != 0)
                mat.SetVector(spotlightPosition_Sp, new Vector4(spotlightPosition.x, spotlightPosition.y, 0, 0));

            if ((groups & MaterialDirtyGroup.BorderGlowHover) != 0)
                mat.SetFloat(borderGlowHover_Sp, borderGlowHover);

            if ((groups & MaterialDirtyGroup.BorderGlowPosition) != 0)
                mat.SetVector(borderGlowPosition_Sp, new Vector4(borderGlowPosition.x, borderGlowPosition.y, 0, 0));

            if ((groups & MaterialDirtyGroup.ClipAmount) != 0)
                mat.SetFloat(clipAmount_Sp, clipAmount);

            if ((groups & MaterialDirtyGroup.InkProgress) != 0)
                mat.SetFloat(inkProgress_Sp, inkProgress);

            if ((groups & MaterialDirtyGroup.CurtainProgress) != 0)
                mat.SetFloat(curtainProgress_Sp, curtainProgress);

            if ((groups & MaterialDirtyGroup.GradientRotation) != 0)
                gradientEffect.WriteRotation(ref mat);

            if ((groups & MaterialDirtyGroup.Gradient) != 0)
                gradientEffect.ModifyMaterial(ref mat);
        }


        private Material m_animatedMaterial;
        private Material m_animatedTemplate;

        /// <summary>
        /// Pooled 模式遇到逐帧动画时，不再把每帧唯一的 uniform 塞进全局材质池
        /// （否则池会按帧增长直至 4096 上限）。改为实例私有的动画材质：
        /// 首次切换时整份写入，之后每帧只写脏分组。
        /// </summary>
        private Material AcquireAnimatedMaterial(Material template)
        {
            if (m_animatedMaterial != null && ReferenceEquals(m_animatedTemplate, template))
            {
                WriteAnimatedUniforms(m_animatedMaterial, m_dirtyGroups);
                m_dirtyGroups = MaterialDirtyGroup.None;
                return m_animatedMaterial;
            }

            ReleaseAnimatedMaterial();
            if (template == null) return null;

            m_animatedMaterial = new Material(template)
            {
                name = template.name + " [ImageEx Animated]",
                hideFlags = HideFlags.DontSave,
            };
            m_animatedTemplate = template;
            WriteMaterialUniforms(m_animatedMaterial);
            m_dirtyGroups = MaterialDirtyGroup.None;
            return m_animatedMaterial;
        }

        private void ReleaseAnimatedMaterial()
        {
            if (m_animatedMaterial == null)
            {
                m_animatedTemplate = null;
                return;
            }

            if (Application.isPlaying)
                UnityEngine.Object.Destroy(m_animatedMaterial);
            else
                UnityEngine.Object.DestroyImmediate(m_animatedMaterial);

            m_animatedMaterial = null;
            m_animatedTemplate = null;
        }

        private Material m_ownedFallback;

        private void ReleasePooledFallback()
        {
            if (m_ownedFallback == null) return;
            if (Application.isPlaying) Destroy(m_ownedFallback);
            else DestroyImmediate(m_ownedFallback);
            m_ownedFallback = null;
        }

        private Material AcquirePooledMaterial(Material template)
        {
            Material probe = ImageExMaterialPool.RentProbe(template);
            WriteMaterialUniforms(probe);
            Material result = ImageExMaterialPool.Acquire(probe, out bool owned);
            ReleasePooledFallback();
            if (owned) m_ownedFallback = result;
            return result;
        }

        private Material ResolvePooledMaterial(Material baseMaterial)
        {
            if (m_animatedMaterial != null && !ReferenceEquals(m_animatedTemplate, baseMaterial))
                ReleaseAnimatedMaterial();

            if (m_animatedMaterial != null && m_dirtyGroups != MaterialDirtyGroup.All)
            {
                if (m_dirtyGroups != MaterialDirtyGroup.None)
                {
                    WriteAnimatedUniforms(m_animatedMaterial, m_dirtyGroups);
                    m_dirtyGroups = MaterialDirtyGroup.None;
                }

                return m_animatedMaterial;
            }

            if (m_dirtyGroups != MaterialDirtyGroup.None && m_dirtyGroups != MaterialDirtyGroup.All)
                return AcquireAnimatedMaterial(baseMaterial);

            ReleaseAnimatedMaterial();

            if (m_dirtyGroups == MaterialDirtyGroup.None
                && m_cachedPooledMaterial != null
                && ReferenceEquals(m_cachedPooledTemplate, baseMaterial))
            {
                return m_cachedPooledMaterial;
            }

            Material pooled = AcquirePooledMaterial(baseMaterial);
            m_cachedPooledMaterial = pooled;
            m_cachedPooledTemplate = baseMaterial;
            m_dirtyGroups = MaterialDirtyGroup.None;
            return pooled;
        }

        public void InitValuesFromSharedMaterial()
        {
            if (m_Material == null) return;
            Material mat = m_Material;

            // 基本设置
            drawShape = (DrawShape)mat.GetInt(drawShape_Sp);

            blurType = (BlurType)mat.GetInt(blurType_Sp);
            blurIntensity = mat.GetFloat(blurIntensity_Sp);

            transitionMode = (TransitionMode)mat.GetInt(transitionMode_Sp);
            transitionTexture = mat.GetTexture(transitionTex_Sp);
            Vector4 st = mat.GetVector(transitionTex_ST_Sp);
            transitionTexScale = new Vector2(st.x, st.y);
            transitionTexOffset = new Vector2(st.z, st.w);
            transitionTexRotation = mat.GetFloat(transitionTexRotation_Sp);
            transitionRate = mat.GetFloat(transitionRate_Sp);
            transitionColor = mat.GetColor(transitionColor_Sp);
            transitionWidth = mat.GetFloat(transitionWidth_Sp);
            transitionSoftness = mat.GetFloat(transitionSoftness_Sp);
            transitionReverse = mat.GetInt(transitionReverse_Sp) == 1;
            transitionSpeed = mat.GetVector(transitionTexSpeed_Sp);
            transitionPatternReverse = mat.GetInt(transitionPatternReverse_Sp) == 1;
            transitionAutoPlaySpeed = mat.GetFloat(transitionAutoPlaySpeed_Sp);
            transitionColorFilter = (ColorMode)mat.GetInt(transitionColorFilter_Sp);
            transitionColorGlow = mat.GetInt(transitionColorGlow_Sp) == 1;
            transitionGradient = mat.GetTexture(transitionGradientTex_Sp);
            transitionRange = mat.GetVector(transitionRange_Sp);
            transitionClamp = mat.GetFloat(transitionClamp_Sp) == 1;
            transitionTexClampPadding = mat.GetFloat(transitionTexClampPadding_Sp);
            transitionUseUv0 = mat.GetFloat(transitionUseUv0_Sp) == 1;

            strokeWidth = mat.GetFloat(strokeWidth_Sp);
            falloffDistance = mat.GetFloat(falloffDistance_Sp);
            shapeSoftness = mat.HasProperty(shapeSoftness_Sp)
                ? Mathf.Clamp(mat.GetFloat(shapeSoftness_Sp), 0.001f, 8f)
                : 1f;
            dither = mat.HasProperty(dither_Sp) && mat.GetInt(dither_Sp) == 1;

            outlineWidth = mat.GetFloat(outlineWidth_Sp);
            outlineColor = mat.GetColor(outlineColor_Sp);
            enableDashedOutline = mat.GetInt(enableDashedOutline_Sp);
            dashLength = mat.GetFloat(dashLength_Sp);
            dashGap = mat.GetFloat(dashGap_Sp);
            dashSoftness = mat.GetFloat(dashSoftness_Sp);
            dashRounded = mat.GetFloat(dashRounded_Sp) > 0.5f;
            dashOffset = mat.GetFloat(dashOffset_Sp);
            customTime = mat.GetFloat(customTime_Sp);

            enableInnerShadow = mat.GetInt(enableInnerShadow_Sp) == 1;
            innerShadowColor = mat.GetColor(innerShadowColor_Sp);
            innerShadowWidth = mat.GetFloat(innerShadowWidth_Sp);
            innerShadowSoftness = mat.GetFloat(innerShadowSoftness_Sp);

            clipMode = (ClipMode)mat.GetInt(clipMode_Sp);
            clipAmount = mat.GetFloat(clipAmount_Sp);
            clipReverse = mat.GetInt(clipReverse_Sp) == 1;
            clipSoftness = mat.GetFloat(clipSoftness_Sp);

            // 阴影镜像方向
            shadowMirrorDirection = (ShadowDirection)mat.GetInt(shadowMirrorDirection_Sp);

            shadowMirrorScale = mat.GetFloat(shadowMirrorScale_Sp);
            shadowMirrorOffset = mat.GetVector(shadowMirrorOffset_Sp);
            shadowMirrorShowSource = mat.GetFloat(shadowMirrorShowSource_Sp) > 0.5f;
            shadowMirrorTintMix = mat.GetFloat(shadowMirrorTintMix_Sp);
            shadowColorFilter = (ColorMode)mat.GetInt(shadowColorFilter_Sp);
            shadowColorGlow = mat.GetInt(shadowColorGlow_Sp) == 1;

            flipHorizontal = mat.GetInt(flipHorizontal_Sp) == 1;
            flipVertical = mat.GetInt(flipVertical_Sp) == 1;
            constrainRotation = mat.GetInt(constrainedRotation_Sp) == 1;
            shapeRotation = mat.GetFloat(shapeRotation_Sp);

            shadowColor = mat.GetColor(shadowColor_Sp);
            shadowBlurIntensity = mat.GetFloat(shadowBlurIntensity_Sp);
            shadowMode = (ShadowMode)mat.GetInt(shadowMode_Sp);
            samplingWidth = mat.GetFloat(samplingWidth_Sp);
            samplingScale = mat.GetFloat(samplingScale_Sp);
            shadowScale = Mathf.Clamp(mat.GetFloat(shadowScale_Sp), 0.1f, 4f);
            allowOutOfBoundsShadow = mat.GetFloat(allowOutOfBoundsShadow_Sp) == 1;

            foreach (IUIImageComponent component in ImageComponents)
            {
                component.InitValuesFromMaterial(ref mat);
            }

            gradientEffect.InitValuesFromMaterial(ref mat);

            // 色调滤镜
            m_ToneIntensity = mat.GetFloat(toneIntensity_Sp);
            m_ToneFilter = (ToneFilter)mat.GetInt(toneFilter_Sp);

            // 独立颜色滤镜
            m_ColorFilterMode = (ColorMode)mat.GetInt(colorFilter_Sp);
            m_ColorValue = mat.GetColor(colorValue_Sp);
            m_ColorIntensity = mat.GetFloat(colorIntensity_Sp);
            m_ColorGlow = mat.GetInt(colorGlow_Sp) == 1;

            // 边缘效果
            m_EdgeWidth = mat.GetFloat(edgeWidth_Sp);
            m_EdgeColorFilterMode = (ColorMode)mat.GetInt(edgeColorFilter_Sp);
            m_EdgeColor = mat.GetColor(edgeColor_Sp);
            m_EdgeColorGlow = mat.GetInt(edgeColorGlow_Sp) == 1;
            m_EdgeShinyRate = mat.GetFloat(edgeShinyRate_Sp);
            m_EdgeShinyWidth = mat.GetFloat(edgeShinyWidth_Sp);
            m_EdgeShinyAutoPlaySpeed = mat.GetFloat(edgeShinyAutoPlaySpeed_Sp);
            m_EdgeMode = (EdgeMode)mat.GetInt(edgeMode_Sp);

            // 采样增强
            m_SamplingIntensity = mat.GetFloat(samplingIntensity_Sp);
            m_SamplingMode = (SamplingFilter)mat.GetInt(samplingMode_Sp);

            // 目标模式
            m_TargetColor = mat.GetColor(targetColor_Sp);
            m_TargetRange = mat.GetFloat(targetRange_Sp);
            m_TargetSoftness = mat.GetFloat(targetSoftness_Sp);
            m_TargetMode = (TargetMode)mat.GetInt(targetMode_Sp);

            // 图案区域
            m_PatternArea = (PatternArea)mat.GetInt(patternArea_Sp);

            // 细节纹理
            m_DetailTex = mat.GetTexture(detailTex_Sp);
            m_DetailIntensity = mat.GetFloat(detailIntensity_Sp);
            m_DetailThreshold = mat.GetVector(detailThreshold_Sp);
            m_DetailColor = mat.GetColor(detailColor_Sp);
            m_DetailMode = (DetailFilter)mat.GetInt(detailMode_Sp);
            Vector4 detailST = mat.GetVector(detailTex_ST_Sp);
            m_DetailTexScale = new Vector2(detailST.x, detailST.y);
            m_DetailTexOffset = new Vector2(detailST.z, detailST.w);
            m_DetailTexSpeed = mat.GetVector(detailTexSpeed_Sp);

            // 渐变纹理
            m_GradientOffset = mat.GetFloat(gradientOffset_Sp);
            m_GradientScale = mat.GetFloat(gradientScale_Sp);
            m_EnableGradientTex = mat.GetInt(gradientTexEnabled_Sp) == 1;
            m_GradientTex = mat.GetTexture(gradientTex_Sp);

            // 图案填充
            patternMode = (PatternMode)mat.GetInt(patternMode_Sp);
            Vector4 patternSizeValue = mat.GetVector(patternSize_Sp);
            patternSize = new Vector2(patternSizeValue.x, patternSizeValue.y);
            Vector4 patternGapValue = mat.GetVector(patternGap_Sp);
            patternGap = new Vector2(patternGapValue.x, patternGapValue.y);
            patternAngle = mat.GetFloat(patternAngle_Sp);
            Vector4 patternOffsetValue = mat.GetVector(patternOffset_Sp);
            patternOffset = new Vector2(patternOffsetValue.x, patternOffsetValue.y);
            patternColor = mat.GetColor(patternColor_Sp);
            patternSoftness = mat.GetFloat(patternSoftness_Sp);
            Vector4 patternFalloffValue = mat.GetVector(patternFalloff_Sp);
            patternFalloff = new Vector2(patternFalloffValue.x, patternFalloffValue.y);
            Vector4 patternOriginValue = mat.GetVector(patternOrigin_Sp);
            patternOrigin = new Vector2(patternOriginValue.x, patternOriginValue.y);
            Vector4 patternSpeedValue = mat.GetVector(patternSpeed_Sp);
            patternSpeed = new Vector2(patternSpeedValue.x, patternSpeedValue.y);
            patternOpacity = mat.GetFloat(patternOpacity_Sp);

            // 边缘辉光
            enableBorderGlow = mat.GetInt(enableBorderGlow_Sp) == 1;
            borderGlowColor = mat.GetColor(borderGlowColor_Sp);
            borderGlowWidth = mat.GetFloat(borderGlowWidth_Sp);
            borderGlowSoftness = mat.GetFloat(borderGlowSoftness_Sp);
            borderGlowAmbient = mat.GetFloat(borderGlowAmbient_Sp);
            borderGlowFollow = mat.GetFloat(borderGlowFollow_Sp);
            borderGlowRadius = mat.GetFloat(borderGlowRadius_Sp);
            borderGlowIntensity = mat.GetFloat(borderGlowIntensity_Sp);
            borderGlowHover = mat.GetFloat(borderGlowHover_Sp);
            Vector4 borderGlowPositionValue = mat.GetVector(borderGlowPosition_Sp);
            borderGlowPosition = new Vector2(borderGlowPositionValue.x, borderGlowPositionValue.y);

            // 由 shader 实际生效的 _SrcBlend/_DstBlend 反查混合模式（材质不存在 _BlendType 属性）
            m_BlendType = BlendTypeFromBlendModes(mat.GetInt(srcBlend_Sp), mat.GetInt(dstBlend_Sp));
        }
    }
}
