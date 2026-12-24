using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 主菜单程序化视觉资源缓存：零外部依赖生成暗角遮罩、金色四芒菱形光标、行光晕、装饰分隔线与火星微粒贴图。
    /// </summary>
    public static class StartMenuVisualAssets
    {
        private static Texture2D s_leftVignetteTex;
        private static Sprite s_leftVignetteSprite;

        private static Texture2D s_topBottomVignetteTex;
        private static Sprite s_topBottomVignetteSprite;

        private static Texture2D s_diamondGlowTex;
        private static Sprite s_diamondGlowSprite;

        private static Texture2D s_rowHighlightGlowTex;
        private static Sprite s_rowHighlightGlowSprite;

        private static Texture2D s_ornamentalRuleTex;
        private static Sprite s_ornamentalRuleSprite;

        private static Texture2D s_emblemHaloTex;
        private static Sprite s_emblemHaloSprite;

        private static Texture2D s_emberGlowTex;
        private static Sprite s_emberGlowSprite;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticAssets()
        {
            DestroySafe(ref s_leftVignetteSprite, ref s_leftVignetteTex);
            DestroySafe(ref s_topBottomVignetteSprite, ref s_topBottomVignetteTex);
            DestroySafe(ref s_diamondGlowSprite, ref s_diamondGlowTex);
            DestroySafe(ref s_rowHighlightGlowSprite, ref s_rowHighlightGlowTex);
            DestroySafe(ref s_ornamentalRuleSprite, ref s_ornamentalRuleTex);
            DestroySafe(ref s_emblemHaloSprite, ref s_emblemHaloTex);
            DestroySafe(ref s_emberGlowSprite, ref s_emberGlowTex);
        }

        private static void DestroySafe(ref Sprite sprite, ref Texture2D tex)
        {
            if (sprite != null)
            {
                if (Application.isPlaying)
                {
                    Object.Destroy(sprite);
                }
                else
                {
                    Object.DestroyImmediate(sprite);
                }
                sprite = null;
            }

            if (tex != null)
            {
                if (Application.isPlaying)
                {
                    Object.Destroy(tex);
                }
                else
                {
                    Object.DestroyImmediate(tex);
                }
                tex = null;
            }
        }

        /// <summary>左侧水平暗青黑渐变遮罩（#04080C），保障左栏排版对比度且不压暗右侧主视觉。</summary>
        public static Sprite LeftVignetteSprite
        {
            get
            {
                if (s_leftVignetteSprite == null)
                {
                    s_leftVignetteTex = CreateLeftVignetteTexture(256, 32);
                    s_leftVignetteSprite = Sprite.Create(
                        s_leftVignetteTex,
                        new Rect(0f, 0f, 256f, 32f),
                        new Vector2(0.5f, 0.5f),
                        100f);
                }

                return s_leftVignetteSprite;
            }
        }

        /// <summary>上下边缘电影暗角渐变遮罩。</summary>
        public static Sprite TopBottomVignetteSprite
        {
            get
            {
                if (s_topBottomVignetteSprite == null)
                {
                    s_topBottomVignetteTex = CreateTopBottomVignetteTexture(32, 256);
                    s_topBottomVignetteSprite = Sprite.Create(
                        s_topBottomVignetteTex,
                        new Rect(0f, 0f, 32f, 256f),
                        new Vector2(0.5f, 0.5f),
                        100f);
                }

                return s_topBottomVignetteSprite;
            }
        }

        /// <summary>金色四芒菱形选中光标。</summary>
        public static Sprite DiamondGlowSprite
        {
            get
            {
                if (s_diamondGlowSprite == null)
                {
                    s_diamondGlowTex = CreateDiamondGlowTexture(96);
                    s_diamondGlowSprite = Sprite.Create(
                        s_diamondGlowTex,
                        new Rect(0f, 0f, 96f, 96f),
                        new Vector2(0.5f, 0.5f),
                        100f);
                }

                return s_diamondGlowSprite;
            }
        }

        /// <summary>选中菜单行背后的水平暖金羽化光晕。</summary>
        public static Sprite RowHighlightGlowSprite
        {
            get
            {
                if (s_rowHighlightGlowSprite == null)
                {
                    s_rowHighlightGlowTex = CreateRowHighlightGlowTexture(256, 48);
                    s_rowHighlightGlowSprite = Sprite.Create(
                        s_rowHighlightGlowTex,
                        new Rect(0f, 0f, 256f, 48f),
                        new Vector2(0.5f, 0.5f),
                        100f);
                }

                return s_rowHighlightGlowSprite;
            }
        }

        /// <summary>古金装饰分隔线（中心菱形节点，两端渐隐）。</summary>
        public static Sprite OrnamentalRuleSprite
        {
            get
            {
                if (s_ornamentalRuleSprite == null)
                {
                    s_ornamentalRuleTex = CreateOrnamentalRuleTexture(512, 16);
                    s_ornamentalRuleSprite = Sprite.Create(
                        s_ornamentalRuleTex,
                        new Rect(0f, 0f, 512f, 16f),
                        new Vector2(0.5f, 0.5f),
                        100f);
                }

                return s_ornamentalRuleSprite;
            }
        }

        /// <summary>徽标背后的柔和径向暖金光晕。</summary>
        public static Sprite EmblemHaloSprite
        {
            get
            {
                if (s_emblemHaloSprite == null)
                {
                    s_emblemHaloTex = CreateRadialGlowTexture(192, new Color(0.98f, 0.79f, 0.38f, 1f), 0.15f, 6.2f);
                    s_emblemHaloSprite = Sprite.Create(
                        s_emblemHaloTex,
                        new Rect(0f, 0f, 192f, 192f),
                        new Vector2(0.5f, 0.5f),
                        100f);
                }

                return s_emblemHaloSprite;
            }
        }

        /// <summary>漂浮火星/尘埃微粒光点。</summary>
        public static Sprite EmberGlowSprite
        {
            get
            {
                if (s_emberGlowSprite == null)
                {
                    s_emberGlowTex = CreateRadialGlowTexture(32, Color.white, 1.0f, 2.4f);
                    s_emberGlowSprite = Sprite.Create(
                        s_emberGlowTex,
                        new Rect(0f, 0f, 32f, 32f),
                        new Vector2(0.5f, 0.5f),
                        100f);
                }

                return s_emberGlowSprite;
            }
        }

        private static Texture2D CreateLeftVignetteTexture(int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            const float r = 4f / 255f;
            const float g = 8f / 255f;
            const float b = 12f / 255f;

            for (int x = 0; x < width; x++)
            {
                float u = x / (float)(width - 1);
                float alpha;
                if (u <= 0.28f)
                {
                    float t = u / 0.28f;
                    alpha = Mathf.Lerp(0.90f, 0.72f, t);
                }
                else if (u <= 0.46f)
                {
                    float t = Mathf.SmoothStep(0f, 1f, (u - 0.28f) / 0.18f);
                    alpha = Mathf.Lerp(0.72f, 0.32f, t);
                }
                else if (u < 0.64f)
                {
                    float t = Mathf.SmoothStep(0f, 1f, (u - 0.46f) / 0.18f);
                    alpha = Mathf.Lerp(0.32f, 0f, t);
                }
                else
                {
                    alpha = 0f;
                }

                var col = new Color(r, g, b, alpha);
                for (int y = 0; y < height; y++)
                {
                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D CreateTopBottomVignetteTexture(int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            const float r = 4f / 255f;
            const float g = 8f / 255f;
            const float b = 12f / 255f;
            const float band = 0.17f; // 中间 66% 为完全透明

            for (int y = 0; y < height; y++)
            {
                float v = y / (float)(height - 1);
                float edgeDist = Mathf.Min(v, 1f - v);
                float alpha = 0f;
                if (edgeDist < band)
                {
                    float t = 1f - edgeDist / band;
                    alpha = 0.44f * t * t;
                }

                var col = new Color(r, g, b, alpha);
                for (int x = 0; x < width; x++)
                {
                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D CreateDiamondGlowTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = size * 0.5f;
            float invHalf = 1f / half;

            Color coreBright = new Color(1.00f, 0.96f, 0.80f, 1f);
            Color goldMid = new Color(1.00f, 0.84f, 0.42f, 1f);
            Color goldOuter = new Color(0.95f, 0.68f, 0.24f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) * invHalf;
                    float dy = (y + 0.5f - half) * invHalf;
                    float ax = Mathf.Abs(dx);
                    float ay = Mathf.Abs(dy);

                    float radial = Mathf.Sqrt(dx * dx + dy * dy);
                    // 旋转 45° 的菱形 SDF
                    float diamondDist = ax + ay;

                    // 中心高亮棱形核
                    float coreMask = Mathf.Clamp01((0.30f - diamondDist) / 0.06f);
                    // 精致暗金轮廓内缘光环
                    float outerRing = Mathf.Clamp01(1f - Mathf.Abs(diamondDist - 0.36f) / 0.06f) * 0.55f;

                    // 细长水平/垂直星芒
                    float hRay = Mathf.Exp(-ay * 22f) * Mathf.Clamp01(1f - ax / 0.94f);
                    hRay = Mathf.Pow(hRay, 1.35f) * 0.85f;
                    float vRay = Mathf.Exp(-ax * 22f) * Mathf.Clamp01(1f - ay / 0.78f);
                    vRay = Mathf.Pow(vRay, 1.35f) * 0.70f;

                    // 柔和暖金径向光晕
                    float haloT = Mathf.Clamp01(1f - radial);
                    float halo = haloT * haloT * haloT * 0.48f;

                    float alpha = Mathf.Clamp01(Mathf.Max(coreMask, Mathf.Max(outerRing, halo + Mathf.Max(hRay, vRay) * 0.9f)));
                    if (alpha <= 0.001f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    Color c = Color.Lerp(goldOuter, goldMid, Mathf.Clamp01(haloT * 1.15f));
                    c = Color.Lerp(c, coreBright, Mathf.Clamp01(coreMask + Mathf.Max(hRay, vRay) * 0.65f));
                    c.a = alpha;
                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D CreateRowHighlightGlowTexture(int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            for (int y = 0; y < height; y++)
            {
                float v = (y + 0.5f) / height;
                float vy = (v - 0.5f) * 2f; // -1..1
                float absVy = Mathf.Abs(vy);
                float vWindow = 1f - Mathf.SmoothStep(0.72f, 1.0f, absVy);
                float vFade = Mathf.Exp(-absVy * absVy * 4.8f) * vWindow;

                // 底部极细微流光金线（距底约 10% 高度，1px 锐利微光）
                float lineDist = Mathf.Abs(v - 0.10f) * height;
                float fineLineV = Mathf.Clamp01(1.15f - lineDist) * 0.36f;

                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width;

                    // 柔和无边界大气晕染（从光标附近渐亮，向右自然消散入暗雾，绝不出现胶囊边缘）
                    float hIn = Mathf.SmoothStep(0.0f, 0.16f, u);
                    float hOut = 1f - Mathf.SmoothStep(0.22f, 0.88f, u);
                    float hGlow = hIn * hOut * hOut;
                    float auraAlpha = 0.115f * hGlow * vFade;

                    // 底部细金线从文字起点向右渐隐
                    float lineIn = Mathf.SmoothStep(0.10f, 0.18f, u);
                    float lineOut = 1f - Mathf.SmoothStep(0.24f, 0.74f, u);
                    float lineAlpha = fineLineV * lineIn * lineOut * lineOut;

                    float finalAlpha = Mathf.Clamp01(auraAlpha + lineAlpha);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, finalAlpha));
                }
            }

            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D CreateOrnamentalRuleTexture(int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float halfW = width * 0.5f;
            float halfH = height * 0.5f;

            for (int y = 0; y < height; y++)
            {
                float py = y + 0.5f;
                float dy = Mathf.Abs(py - halfH);

                for (int x = 0; x < width; x++)
                {
                    float px = x + 0.5f;
                    float dx = Mathf.Abs(px - halfW);
                    float uDist = dx / halfW; // 0 center -> 1 edge

                    // 中心小菱形节点（宽高各约 10px）
                    float diamondDist = (dx / 6.5f) + (dy / 5.2f);
                    float diamondMask = Mathf.Clamp01((1.0f - diamondDist) * 4.5f);
                    // 菱形两侧装饰小点
                    float sideDotLeft = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(px, py), new Vector2(halfW - 18f, halfH)) / 2.2f);
                    float sideDotRight = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(px, py), new Vector2(halfW + 18f, halfH)) / 2.2f);
                    float sideDotMask = Mathf.Max(sideDotLeft, sideDotRight) * 0.85f;

                    // 细长水平线条（中心留空给菱形，向外渐隐至 0）
                    float lineStartFade = Mathf.Clamp01((dx - 24f) / 10f);
                    float lineEndFade = Mathf.Clamp01(1f - uDist);
                    lineEndFade = lineEndFade * lineEndFade;
                    float lineThickness = Mathf.Clamp01(1.35f - dy) * 0.78f;
                    float lineGlow = Mathf.Exp(-dy * 0.9f) * 0.16f;
                    float lineMask = (lineThickness + lineGlow) * lineStartFade * lineEndFade;

                    float alpha = Mathf.Clamp01(Mathf.Max(diamondMask, Mathf.Max(sideDotMask, lineMask)));
                    if (alpha <= 0.001f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    // 中心稍亮香槟金，两侧古金
                    Color baseGold = new Color(0.79f, 0.65f, 0.36f, 1f);
                    Color brightGold = new Color(1.00f, 0.90f, 0.62f, 1f);
                    Color col = Color.Lerp(baseGold, brightGold, Mathf.Clamp01(diamondMask * 0.9f + sideDotMask * 0.4f));
                    col.a = alpha;
                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D CreateRadialGlowTexture(int size, Color tint, float peakAlpha, float exponent)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = size * 0.5f;
            float invHalf = 1f / half;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) * invHalf;
                    float dy = (y + 0.5f - half) * invHalf;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r >= 1f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    float edgeWindow = 1f - Mathf.SmoothStep(0.72f, 1.0f, r);
                    float falloff = Mathf.Exp(-r * r * exponent) * edgeWindow;
                    tex.SetPixel(x, y, new Color(tint.r, tint.g, tint.b, peakAlpha * falloff));
                }
            }

            tex.Apply(false, false);
            return tex;
        }
    }
}
