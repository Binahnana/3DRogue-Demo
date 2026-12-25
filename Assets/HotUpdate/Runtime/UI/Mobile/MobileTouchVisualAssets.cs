using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 移动端双摇杆与战术按钮程序化贴图缓存库（零外部贴图依赖，暗金末日工业风）。
    /// </summary>
    public static class MobileTouchVisualAssets
    {
        private static Texture2D s_joystickBaseTex;
        private static Sprite s_joystickBaseSprite;
        private static Texture2D s_joystickKnobTex;
        private static Sprite s_joystickKnobSprite;
        private static Texture2D s_actionBtnBgTex;
        private static Sprite s_actionBtnBgSprite;
        private static Texture2D s_actionBtnFillTex;
        private static Sprite s_actionBtnFillSprite;
        private static Texture2D s_aimArrowTex;
        private static Sprite s_aimArrowSprite;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticAssets()
        {
            DestroySafe(ref s_joystickBaseSprite, ref s_joystickBaseTex);
            DestroySafe(ref s_joystickKnobSprite, ref s_joystickKnobTex);
            DestroySafe(ref s_actionBtnBgSprite, ref s_actionBtnBgTex);
            DestroySafe(ref s_actionBtnFillSprite, ref s_actionBtnFillTex);
            DestroySafe(ref s_aimArrowSprite, ref s_aimArrowTex);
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

        /// <summary>256x256 抗锯齿暗金双环底座 + 4 向精工刻度线。</summary>
        public static Sprite JoystickBaseSprite
        {
            get
            {
                if (s_joystickBaseSprite == null)
                {
                    s_joystickBaseTex = CreateJoystickBaseTexture(256);
                    s_joystickBaseSprite = Sprite.Create(s_joystickBaseTex, new Rect(0, 0, 256, 256), new Vector2(0.5f, 0.5f), 100f);
                }

                return s_joystickBaseSprite;
            }
        }

        /// <summary>128x128 暗金外圈 + 内发光实心摇杆头。</summary>
        public static Sprite JoystickKnobSprite
        {
            get
            {
                if (s_joystickKnobSprite == null)
                {
                    s_joystickKnobTex = CreateJoystickKnobTexture(128);
                    s_joystickKnobSprite = Sprite.Create(s_joystickKnobTex, new Rect(0, 0, 128, 128), new Vector2(0.5f, 0.5f), 100f);
                }

                return s_joystickKnobSprite;
            }
        }

        /// <summary>128x128 圆形暗金工业按钮底座。</summary>
        public static Sprite ActionButtonBgSprite
        {
            get
            {
                if (s_actionBtnBgSprite == null)
                {
                    s_actionBtnBgTex = CreateActionButtonBgTexture(128);
                    s_actionBtnBgSprite = Sprite.Create(s_actionBtnBgTex, new Rect(0, 0, 128, 128), new Vector2(0.5f, 0.5f), 100f);
                }

                return s_actionBtnBgSprite;
            }
        }

        /// <summary>128x128 圆形实心贴图，用于 Image.Type.Filled Radial360 冷却/换弹进度遮罩。</summary>
        public static Sprite ActionButtonFillSprite
        {
            get
            {
                if (s_actionBtnFillSprite == null)
                {
                    s_actionBtnFillTex = CreateActionButtonFillTexture(128);
                    s_actionBtnFillSprite = Sprite.Create(s_actionBtnFillTex, new Rect(0, 0, 128, 128), new Vector2(0.5f, 0.5f), 100f);
                }

                return s_actionBtnFillSprite;
            }
        }

        /// <summary>64x64 方向指示三角（默认朝 +Y 上方），贴在右摇杆外缘随瞄准角旋转。</summary>
        public static Sprite AimArrowSprite
        {
            get
            {
                if (s_aimArrowSprite == null)
                {
                    s_aimArrowTex = CreateAimArrowTexture(64);
                    s_aimArrowSprite = Sprite.Create(s_aimArrowTex, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f);
                }

                return s_aimArrowSprite;
            }
        }

        private static Texture2D CreateJoystickBaseTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "MobileJoystickBase_Tex",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float c = size * 0.5f;
            float outerR = c - 4f;
            float innerRingR = outerR * 0.58f;

            Color fillColor = new Color(0.11f, 0.095f, 0.075f, 0.58f);
            Color outerEdgeDark = new Color(0.03f, 0.024f, 0.018f, 0.90f);
            Color brassRing = new Color(0.86f, 0.69f, 0.36f, 0.92f);
            Color innerRingCol = new Color(0.82f, 0.65f, 0.34f, 0.42f);
            Color tickCol = new Color(0.96f, 0.82f, 0.48f, 0.78f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) - c;
                    float dy = (y + 0.5f) - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);

                    if (r > outerR + 1.5f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    float aa = Mathf.Clamp01(outerR + 1f - r);
                    float grad = Mathf.Clamp01(r / outerR);
                    Color col = Color.Lerp(fillColor * 1.15f, fillColor * 0.72f, grad);
                    col.a = Mathf.Lerp(0.46f, 0.68f, grad);

                    // 暗黑外描边
                    if (r > outerR - 3.5f)
                    {
                        col = Color.Lerp(col, outerEdgeDark, Mathf.Clamp01((r - (outerR - 3.5f)) * 0.7f));
                    }

                    // 暗金主外环
                    float outerRingDist = Mathf.Abs(r - (outerR - 6.5f));
                    if (outerRingDist < 3.5f)
                    {
                        float blend = Mathf.Clamp01(1f - outerRingDist / 3.5f);
                        col = Color.Lerp(col, brassRing, blend);
                    }

                    // 内参考虚环
                    float innerRingDist = Mathf.Abs(r - innerRingR);
                    if (innerRingDist < 1.8f)
                    {
                        float blend = Mathf.Clamp01(1f - innerRingDist / 1.8f) * innerRingCol.a;
                        col = Color.Lerp(col, new Color(innerRingCol.r, innerRingCol.g, innerRingCol.b, 1f), blend);
                    }

                    // 四向精工刻度线
                    bool onVerticalTick = Mathf.Abs(dx) < 2.2f && Mathf.Abs(dy) > innerRingR + 10f && Mathf.Abs(dy) < outerR - 14f;
                    bool onHorizontalTick = Mathf.Abs(dy) < 2.2f && Mathf.Abs(dx) > innerRingR + 10f && Mathf.Abs(dx) < outerR - 14f;
                    if (onVerticalTick || onHorizontalTick)
                    {
                        float edgeDist = onVerticalTick ? (2.2f - Mathf.Abs(dx)) : (2.2f - Mathf.Abs(dy));
                        float tickBlend = Mathf.Clamp01(edgeDist) * tickCol.a;
                        col = Color.Lerp(col, new Color(tickCol.r, tickCol.g, tickCol.b, 1f), tickBlend);
                    }

                    col.a *= aa;
                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D CreateJoystickKnobTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "MobileJoystickKnob_Tex",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float c = size * 0.5f;
            float maxR = c - 4f;
            Color centerGlow = new Color(0.96f, 0.88f, 0.68f, 0.96f);
            Color midFill = new Color(0.45f, 0.36f, 0.22f, 0.95f);
            Color outerRing = new Color(0.96f, 0.78f, 0.38f, 1.0f);
            Color edgeDark = new Color(0.08f, 0.06f, 0.04f, 0.96f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) - c;
                    float dy = (y + 0.5f) - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > maxR + 1.5f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    float aa = Mathf.Clamp01(maxR + 1f - r);
                    float t = Mathf.Clamp01(r / maxR);
                    Color col;
                    if (t < 0.34f)
                    {
                        float k = t / 0.34f;
                        col = Color.Lerp(centerGlow, midFill, k * k);
                    }
                    else if (t < 0.76f)
                    {
                        float highlight = Mathf.Clamp01((-dy / maxR) * 0.16f + 0.08f);
                        col = Color.Lerp(midFill, midFill * 0.52f, (t - 0.34f) / 0.42f);
                        col.r = Mathf.Clamp01(col.r + highlight);
                        col.g = Mathf.Clamp01(col.g + highlight * 0.85f);
                        col.b = Mathf.Clamp01(col.b + highlight * 0.55f);
                        col.a = 0.95f;
                    }
                    else if (t < 0.92f)
                    {
                        col = outerRing;
                    }
                    else
                    {
                        col = edgeDark;
                    }

                    col.a *= aa;
                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D CreateActionButtonBgTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "MobileActionBtnBg_Tex",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float c = size * 0.5f;
            float outerR = c - 3f;
            Color fillTop = new Color(0.24f, 0.20f, 0.15f, 0.88f);
            Color fillBottom = new Color(0.11f, 0.09f, 0.07f, 0.94f);
            Color rimCol = new Color(0.92f, 0.74f, 0.38f, 0.96f);
            Color edgeDark = new Color(0.03f, 0.025f, 0.02f, 0.98f);

            for (int y = 0; y < size; y++)
            {
                float grad = (float)y / (size - 1);
                Color baseFill = Color.Lerp(fillBottom, fillTop, grad);

                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) - c;
                    float dy = (y + 0.5f) - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > outerR + 1.5f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    float aa = Mathf.Clamp01(outerR + 1f - r);
                    Color col = baseFill;

                    float rimDist = Mathf.Abs(r - (outerR - 4.5f));
                    if (rimDist < 3.0f)
                    {
                        col = Color.Lerp(col, rimCol, Mathf.Clamp01(1f - rimDist / 3.0f));
                    }
                    else if (r > outerR - 2.2f)
                    {
                        col = Color.Lerp(col, edgeDark, Mathf.Clamp01((r - (outerR - 2.2f)) * 0.8f));
                    }

                    col.a *= aa;
                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D CreateActionButtonFillTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "MobileActionBtnFill_Tex",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float c = size * 0.5f;
            float outerR = c - 4f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) - c;
                    float dy = (y + 0.5f) - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float aa = Mathf.Clamp01(outerR + 0.75f - r);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, aa));
                }
            }

            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D CreateAimArrowTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "MobileAimArrow_Tex",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float cx = size * 0.5f;
            float tipY = size - 6f;
            float baseY = 16f;
            float halfBase = size * 0.34f;
            float notchY = 26f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f;
                    float py = y + 0.5f;

                    if (py < baseY || py > tipY)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    float t = (py - baseY) / (tipY - baseY);
                    float allowedHalf = Mathf.Lerp(halfBase, 0f, t);
                    float dx = Mathf.Abs(px - cx);

                    float distOuter = allowedHalf - dx;
                    if (distOuter < -1f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    float notchCut = py < notchY ? (notchY - py) - dx * 0.55f : -10f;
                    if (notchCut > 1f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    float aaOuter = Mathf.Clamp01(distOuter + 0.75f);
                    float aaNotch = notchCut > -1f ? Mathf.Clamp01(1f - notchCut * 0.5f) : 1f;
                    Color c = Color.Lerp(new Color(1f, 0.80f, 0.35f, 1f), new Color(1f, 0.96f, 0.82f, 1f), t);
                    c.a *= aaOuter * aaNotch;
                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply(false, false);
            return tex;
        }
    }
}
