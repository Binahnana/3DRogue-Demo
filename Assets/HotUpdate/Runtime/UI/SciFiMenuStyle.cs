using UnityEngine;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 统一科幻青灰切角玻璃菜单样式库：程序化生成并缓存 9-Slice 切角面板/按钮/滑条 Sprite，零外部资源依赖。
    /// </summary>
    public static class SciFiMenuStyle
    {
        // 核心配色（对齐参考图：暗青透明底、发光冰青描边与文字）
        public static readonly Color BackdropColor = new Color(0.016f, 0.039f, 0.055f, 0.72f);    // #040A0E
        public static readonly Color PanelFillTint = Color.white;                                  // 保留纹理本身暗青玻璃底色
        public static readonly Color TitleColor = new Color(0.710f, 0.965f, 1.000f, 1f);           // #B5F6FF
        public static readonly Color LabelColor = new Color(0.494f, 0.788f, 0.839f, 1f);           // #7EC9D6
        public static readonly Color BodyColor = new Color(0.824f, 0.957f, 0.980f, 1f);            // #D2F4FA
        public static readonly Color MutedColor = new Color(0.380f, 0.590f, 0.640f, 1f);           // #6196A3
        public static readonly Color AccentCyan = new Color(0.482f, 0.914f, 0.969f, 1f);           // #7BE9F7
        public static readonly Color AccentGold = new Color(0.984f, 0.784f, 0.259f, 1f);           // #FBC842
        public static readonly Color DangerColor = new Color(0.965f, 0.365f, 0.435f, 1f);          // #F65D6F
        public static readonly Color ButtonHoverTint = new Color(1.18f, 1.24f, 1.26f, 1f);
        public static readonly Color ButtonActiveTint = new Color(0.78f, 0.86f, 0.90f, 1f);

        private static Texture2D s_panelTex;
        private static Sprite s_panelSprite;
        private static Texture2D s_buttonTex;
        private static Sprite s_buttonSprite;
        private static Texture2D s_cardTex;
        private static Sprite s_cardSprite;
        private static Texture2D s_sliderTrackTex;
        private static Sprite s_sliderTrackSprite;
        private static Texture2D s_sliderFillTex;
        private static Sprite s_sliderFillSprite;
        private static Texture2D s_sliderHandleTex;
        private static Sprite s_sliderHandleSprite;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticAssets()
        {
            DestroySafe(ref s_panelSprite, ref s_panelTex);
            DestroySafe(ref s_buttonSprite, ref s_buttonTex);
            DestroySafe(ref s_cardSprite, ref s_cardTex);
            DestroySafe(ref s_sliderTrackSprite, ref s_sliderTrackTex);
            DestroySafe(ref s_sliderFillSprite, ref s_sliderFillTex);
            DestroySafe(ref s_sliderHandleSprite, ref s_sliderHandleTex);
        }

        private static void DestroySafe(ref Sprite sprite, ref Texture2D tex)
        {
            if (sprite != null)
            {
                Object.Destroy(sprite);
                sprite = null;
            }

            if (tex != null)
            {
                Object.Destroy(tex);
                tex = null;
            }
        }

        /// <summary>切角暗青玻璃主面板 Sprite（左上、右下 45° 切角 + 双层描边）。</summary>
        public static Sprite PanelSprite
        {
            get
            {
                if (s_panelSprite == null)
                {
                    s_panelTex = CreateChamferedTexture(
                        size: 96,
                        chamferTL: 18,
                        chamferBR: 18,
                        fillTop: new Color(0.11f, 0.25f, 0.30f, 0.88f),
                        fillBottom: new Color(0.05f, 0.14f, 0.18f, 0.92f),
                        outerBorder: new Color(0.02f, 0.06f, 0.08f, 0.95f),
                        innerBorder: new Color(0.36f, 0.65f, 0.71f, 0.95f),
                        innerHighlight: new Color(0.55f, 0.90f, 0.96f, 0.25f),
                        outerThickness: 2f,
                        innerThickness: 2f);
                    s_panelSprite = Sprite.Create(s_panelTex, new Rect(0, 0, 96, 96), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(24, 24, 24, 24));
                }

                return s_panelSprite;
            }
        }

        /// <summary>切角科幻按钮 Sprite（暗青立体渐变 + 冰青内发光边框）。</summary>
        public static Sprite ButtonSprite
        {
            get
            {
                if (s_buttonSprite == null)
                {
                    s_buttonTex = CreateChamferedTexture(
                        size: 64,
                        chamferTL: 12,
                        chamferBR: 12,
                        fillTop: new Color(0.13f, 0.31f, 0.36f, 0.92f),
                        fillBottom: new Color(0.04f, 0.13f, 0.16f, 0.96f),
                        outerBorder: new Color(0.01f, 0.04f, 0.06f, 1.0f),
                        innerBorder: new Color(0.45f, 0.82f, 0.88f, 0.95f),
                        innerHighlight: new Color(0.68f, 0.96f, 1.00f, 0.30f),
                        outerThickness: 2f,
                        innerThickness: 1.5f);
                    s_buttonSprite = Sprite.Create(s_buttonTex, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(18, 18, 18, 18));
                }

                return s_buttonSprite;
            }
        }

        /// <summary>子卡片切角玻璃 Sprite（中性亮度，方便通过 Image.color 按稀有度或状态染色）。</summary>
        public static Sprite CardSprite
        {
            get
            {
                if (s_cardSprite == null)
                {
                    s_cardTex = CreateChamferedTexture(
                        size: 64,
                        chamferTL: 10,
                        chamferBR: 10,
                        fillTop: new Color(0.75f, 0.88f, 0.92f, 0.92f),
                        fillBottom: new Color(0.52f, 0.66f, 0.72f, 0.95f),
                        outerBorder: new Color(0.08f, 0.14f, 0.17f, 0.95f),
                        innerBorder: new Color(0.95f, 0.98f, 1.00f, 0.85f),
                        innerHighlight: new Color(1.00f, 1.00f, 1.00f, 0.25f),
                        outerThickness: 1.5f,
                        innerThickness: 1.5f);
                    s_cardSprite = Sprite.Create(s_cardTex, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(16, 16, 16, 16));
                }

                return s_cardSprite;
            }
        }

        /// <summary>圆角细槽滑条背景 Sprite。</summary>
        public static Sprite SliderTrackSprite
        {
            get
            {
                if (s_sliderTrackSprite == null)
                {
                    s_sliderTrackTex = CreatePillTexture(32, 16, new Color(0.03f, 0.09f, 0.12f, 0.90f), new Color(0.24f, 0.48f, 0.54f, 0.65f), 1.5f);
                    s_sliderTrackSprite = Sprite.Create(s_sliderTrackTex, new Rect(0, 0, 32, 16), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(8, 0, 8, 0));
                }

                return s_sliderTrackSprite;
            }
        }

        /// <summary>发光冰青滑条填充 Sprite。</summary>
        public static Sprite SliderFillSprite
        {
            get
            {
                if (s_sliderFillSprite == null)
                {
                    s_sliderFillTex = CreatePillTexture(32, 16, new Color(0.62f, 0.93f, 0.98f, 1f), new Color(0.84f, 0.99f, 1f, 0.95f), 1.0f);
                    s_sliderFillSprite = Sprite.Create(s_sliderFillTex, new Rect(0, 0, 32, 16), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(8, 0, 8, 0));
                }

                return s_sliderFillSprite;
            }
        }

        /// <summary>带外发光光晕的圆形滑条手柄 Sprite。</summary>
        public static Sprite SliderHandleSprite
        {
            get
            {
                if (s_sliderHandleSprite == null)
                {
                    s_sliderHandleTex = CreateGlowingOrbTexture(40);
                    s_sliderHandleSprite = Sprite.Create(s_sliderHandleTex, new Rect(0, 0, 40, 40), new Vector2(0.5f, 0.5f), 100f);
                }

                return s_sliderHandleSprite;
            }
        }

        /// <summary>应用统一科幻切角主面板外观。</summary>
        public static void ApplyPanelStyle(Image image)
        {
            if (image == null) return;
            image.sprite = PanelSprite;
            image.type = Image.Type.Sliced;
            image.color = PanelFillTint;
        }

        /// <summary>应用统一科幻切角按钮外观与悬停/按下变色。</summary>
        public static void ApplyButtonStyle(Button button, Image image, Color? tintOverride = null)
        {
            if (image != null)
            {
                image.sprite = ButtonSprite;
                image.type = Image.Type.Sliced;
                image.color = tintOverride ?? Color.white;
            }

            if (button != null)
            {
                button.transition = Selectable.Transition.ColorTint;
                ColorBlock cb = button.colors;
                cb.normalColor = Color.white;
                cb.highlightedColor = ButtonHoverTint;
                cb.pressedColor = ButtonActiveTint;
                cb.selectedColor = Color.white;
                cb.disabledColor = new Color(0.55f, 0.62f, 0.65f, 0.65f);
                cb.fadeDuration = 0.08f;
                button.colors = cb;
            }
        }

        private static Texture2D CreateChamferedTexture(
            int size,
            float chamferTL,
            float chamferBR,
            Color fillTop,
            Color fillBottom,
            Color outerBorder,
            Color innerBorder,
            Color innerHighlight,
            float outerThickness,
            float innerThickness)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            const float invSqrt2 = 0.70710678f;

            for (int y = 0; y < size; y++)
            {
                float grad = (float)y / (size - 1);
                Color baseFill = Color.Lerp(fillBottom, fillTop, grad);

                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f;
                    float py = y + 0.5f;

                    float distLeft = px;
                    float distRight = size - px;
                    float distBottom = py;
                    float distTop = size - py;
                    // 左上角切角距离 (y 大, x 小)
                    float distTL = (px + (size - py) - chamferTL) * invSqrt2;
                    // 右下角切角距离 (x 大, y 小)
                    float distBR = ((size - px) + py - chamferBR) * invSqrt2;

                    float d = Mathf.Min(
                        Mathf.Min(Mathf.Min(distLeft, distRight), Mathf.Min(distBottom, distTop)),
                        Mathf.Min(distTL, distBR));

                    if (d < 0f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    float aa = Mathf.Clamp01(d);
                    Color c;
                    if (d < outerThickness)
                    {
                        c = outerBorder;
                    }
                    else if (d < outerThickness + innerThickness)
                    {
                        c = innerBorder;
                    }
                    else if (d < outerThickness + innerThickness + 2.5f)
                    {
                        float h = 1f - (d - outerThickness - innerThickness) / 2.5f;
                        c = Color.Lerp(baseFill, new Color(innerHighlight.r, innerHighlight.g, innerHighlight.b, 1f), h * innerHighlight.a);
                        c.a = baseFill.a;
                    }
                    else
                    {
                        c = baseFill;
                    }

                    c.a *= aa;
                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D CreatePillTexture(int width, int height, Color fill, Color border, float borderThickness)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float r = height * 0.5f;
            float leftCx = r;
            float rightCx = width - r;
            float cy = height * 0.5f;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float px = x + 0.5f;
                    float py = y + 0.5f;
                    float cx = Mathf.Clamp(px, leftCx, rightCx);
                    float dist = r - Vector2.Distance(new Vector2(px, py), new Vector2(cx, cy));
                    if (dist < 0f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    Color c = dist < borderThickness ? border : fill;
                    c.a *= Mathf.Clamp01(dist);
                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D CreateGlowingOrbTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float center = size * 0.5f;
            float maxR = size * 0.5f;
            float coreR = size * 0.25f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(center, center));
                    if (dist > maxR)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    if (dist <= coreR)
                    {
                        tex.SetPixel(x, y, new Color(0.84f, 0.99f, 1f, 1f));
                    }
                    else
                    {
                        float t = 1f - Mathf.Clamp01((dist - coreR) / (maxR - coreR));
                        float alpha = t * t * 0.72f;
                        tex.SetPixel(x, y, new Color(0.45f, 0.91f, 0.98f, alpha));
                    }
                }
            }

            tex.Apply(false, false);
            return tex;
        }
    }
}
