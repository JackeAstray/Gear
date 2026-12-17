using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Gear.Common;

namespace Gear.Utilities.UI.ImageExtensions
{
    /// <summary>
    /// ImageEx 的材质签名池：把“最终 uniform 完全一致”的实例指向同一份材质，
    /// 让同设置的卡片/列表项可以合批（<see cref="MaterialMode.Pooled"/> 专用）。
    /// <para>
    /// 签名来自材质本身（shader 属性逐个取值 + 关键字），不依赖组件字段列表，
    /// 因此新增 shader 属性时不需要同步维护一份哈希清单。
    /// </para>
    /// </summary>
    internal static class ImageExMaterialPool
    {
        private const int MaxEntries = 4096;

        private static readonly Dictionary<(int ShaderId, ulong Signature), Material> s_pool =
            new Dictionary<(int, ulong), Material>();
        private static readonly Dictionary<Shader, (int Id, ShaderPropertyType Type)[]> s_shaderLayouts =
            new Dictionary<Shader, (int, ShaderPropertyType)[]>();

        private static bool s_warned;
        // 只保留一个未交给渲染器的样本。取出时先清空槽位，嵌套调用也不会共享写入。
        private static Material s_spare;

        internal static Material RentProbe(Material template)
        {
            var probe = s_spare;
            s_spare = null;
            if (probe != null && probe.shader == template.shader)
            {
                probe.CopyPropertiesFromMaterial(template);
                return probe;
            }
            if (probe != null) DestroyProbe(probe);
            return new Material(template) { hideFlags = HideFlags.HideAndDontSave };
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterReloadCleanup()
        {
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= ResetStatics;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += ResetStatics;
            UnityEditor.EditorApplication.projectChanged -= ClearShaderLayouts;
            UnityEditor.EditorApplication.projectChanged += ClearShaderLayouts;
        }

        private static void ClearShaderLayouts() => s_shaderLayouts.Clear();
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            if (s_spare != null) DestroyProbe(s_spare);
            s_spare = null;
            foreach (var pooled in s_pool.Values)
                if (pooled != null) DestroyProbe(pooled);
            s_pool.Clear();
            s_shaderLayouts.Clear();
            s_warned = false;
        }

        /// <summary>
        /// 签名命中时复用已有材质并回收样本，
        /// 否则把样本收进池。池满后返回样本本身（退化为独立材质，但不再登记）。
        /// </summary>
        internal static Material Acquire(Material probe, out bool ownedByCaller)
        {
            ownedByCaller = true;
            if (probe == null) return null;

            Shader shader = probe.shader;
            if (shader == null) return probe;

            var key = (shader.GetInstanceID(), ComputeSignature(probe));
            if (s_pool.TryGetValue(key, out Material existing) && existing != null)
            {
                ownedByCaller = false;
                if (s_spare == null) s_spare = probe;
                else DestroyProbe(probe);
                return existing;
            }

            if (s_pool.Count >= MaxEntries)
            {
                if (!s_warned)
                {
                    s_warned = true;
                    Log.Warning("[ImageEx] Pooled 材质的唯一设置超过 " + MaxEntries
                        + " 个，后续实例将回退为独立材质；请减少每实例独有的设置，或改用 Dynamic 模式。");
                }
                return probe;
            }

            ownedByCaller = false;
            probe.name = "ImageEx Pooled";
            s_pool[key] = probe;
            return probe;
        }

        private static void DestroyProbe(Material probe)
        {
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(probe);
            else
                UnityEngine.Object.DestroyImmediate(probe);
        }

        private static ulong ComputeSignature(Material material)
        {
            Shader shader = material.shader;
            ulong hash = 14695981039346656037UL;
            hash = Mix(hash, (uint)material.renderQueue);

            foreach (var (id, type) in GetShaderLayout(shader))
            {
                switch (type)
                {
                    case ShaderPropertyType.Float:
                    case ShaderPropertyType.Range:
                        hash = Mix(hash, (uint)BitConverter.SingleToInt32Bits(material.GetFloat(id)));
                        break;
                    case ShaderPropertyType.Int:
                        hash = Mix(hash, (uint)material.GetInt(id));
                        break;
                    case ShaderPropertyType.Color:
                    {
                        Color color = material.GetColor(id);
                        hash = Mix(hash, (uint)BitConverter.SingleToInt32Bits(color.r));
                        hash = Mix(hash, (uint)BitConverter.SingleToInt32Bits(color.g));
                        hash = Mix(hash, (uint)BitConverter.SingleToInt32Bits(color.b));
                        hash = Mix(hash, (uint)BitConverter.SingleToInt32Bits(color.a));
                        break;
                    }
                    case ShaderPropertyType.Vector:
                    {
                        Vector4 vector = material.GetVector(id);
                        hash = Mix(hash, (uint)BitConverter.SingleToInt32Bits(vector.x));
                        hash = Mix(hash, (uint)BitConverter.SingleToInt32Bits(vector.y));
                        hash = Mix(hash, (uint)BitConverter.SingleToInt32Bits(vector.z));
                        hash = Mix(hash, (uint)BitConverter.SingleToInt32Bits(vector.w));
                        break;
                    }
                    case ShaderPropertyType.Texture:
                    {
                        Texture texture = material.GetTexture(id);
                        hash = Mix(hash, (ulong)(texture != null ? texture.GetInstanceID() : 0));
                        Vector2 scale = material.GetTextureScale(id);
                        Vector2 offset = material.GetTextureOffset(id);
                        hash = Mix(hash, (uint)BitConverter.SingleToInt32Bits(scale.x));
                        hash = Mix(hash, (uint)BitConverter.SingleToInt32Bits(scale.y));
                        hash = Mix(hash, (uint)BitConverter.SingleToInt32Bits(offset.x));
                        hash = Mix(hash, (uint)BitConverter.SingleToInt32Bits(offset.y));
                        break;
                    }
                }
            }

            string[] keywords = material.shaderKeywords;
            if (keywords != null && keywords.Length > 0)
            {
                Array.Sort(keywords, StringComparer.Ordinal);
                for (int i = 0; i < keywords.Length; i++)
                {
                    hash = MixString(hash, keywords[i]);
                }
            }

            return hash;
        }

        private static (int Id, ShaderPropertyType Type)[] GetShaderLayout(Shader shader)
        {
            if (s_shaderLayouts.TryGetValue(shader, out var layout)) return layout;

            // 属性 ID 和类型只随着色器变化。材质值仍按原顺序逐项读取。
            layout = new (int, ShaderPropertyType)[shader.GetPropertyCount()];
            for (int i = 0; i < layout.Length; i++)
                layout[i] = (shader.GetPropertyNameId(i), shader.GetPropertyType(i));
            s_shaderLayouts.Add(shader, layout);
            return layout;
        }

        private static ulong Mix(ulong hash, uint value)
        {
            hash ^= value;
            hash *= 1099511628211UL;
            return hash;
        }

        private static ulong Mix(ulong hash, ulong value)
        {
            hash ^= value;
            hash *= 1099511628211UL;
            return hash;
        }

        private static ulong MixString(ulong hash, string value)
        {
            if (string.IsNullOrEmpty(value)) return Mix(hash, uint.MaxValue);
            for (int i = 0; i < value.Length; i++)
            {
                hash = Mix(hash, value[i]);
            }
            return Mix(hash, (uint)value.Length);
        }
    }
}
