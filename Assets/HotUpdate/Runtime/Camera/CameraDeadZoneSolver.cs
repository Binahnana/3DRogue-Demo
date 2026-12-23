using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 单帧中心死区求解结果（仅作返回值与局部变量使用，不放入泛型容器或委托）。
    /// </summary>
    public readonly struct CameraDeadZoneEvaluation
    {
        /// <summary>求解后的逻辑死区锚点。</summary>
        public readonly Vector3 AnchorPoint;

        /// <summary>目标焦点相对于计算前锚点在摄像机水平基底上的偏移（X=右，Y=前）。</summary>
        public readonly Vector2 LocalOffsetXZ;

        /// <summary>当前生效的水平死区半宽/半深（圆形模式下 X=Y=半径）。</summary>
        public readonly Vector2 HalfExtentsXZ;

        /// <summary>目标是否超出了当前死区边界并触发锚点推移。</summary>
        public readonly bool IsTargetOutsideDeadZone;

        /// <summary>目标相对死区边界的归一化距离（&lt;= 1 表示在死区内，&gt; 1 表示超出）。</summary>
        public readonly float NormalizedDistance;

        /// <summary>
        /// 构造死区求解结果。
        /// </summary>
        public CameraDeadZoneEvaluation(
            Vector3 anchorPoint,
            Vector2 localOffsetXZ,
            Vector2 halfExtentsXZ,
            bool isTargetOutsideDeadZone,
            float normalizedDistance)
        {
            AnchorPoint = anchorPoint;
            LocalOffsetXZ = localOffsetXZ;
            HalfExtentsXZ = halfExtentsXZ;
            IsTargetOutsideDeadZone = isTargetOutsideDeadZone;
            NormalizedDistance = normalizedDistance;
        }
    }

    /// <summary>
    /// 摄像机中心死区纯静态无 GC 数学求解器。
    /// </summary>
    public static class CameraDeadZoneSolver
    {
        private const float FallbackFovDegrees = 45f;
        private const float FallbackAspect = 16f / 9f;
        private const float ZeroExtentEpsilon = 0.00001f;

        /// <summary>
        /// 根据死区模式与当前相机参数解析水平 XZ 半宽/半深（圆形模式返回 (radius, radius)）。
        /// </summary>
        public static Vector2 ResolveHalfExtentsXZ(
            CameraDeadZoneSettings settings,
            Camera camera,
            float distance,
            float pitchAngle)
        {
            if (settings == null)
            {
                return Vector2.zero;
            }

            if (settings.Space == CameraDeadZoneSpace.WorldXZ)
            {
                if (settings.Shape == CameraDeadZoneShape.Circle)
                {
                    float r = Mathf.Max(0f, settings.WorldRadius);
                    return new Vector2(r, r);
                }

                Vector2 ext = settings.WorldHalfExtentsXZ;
                return new Vector2(Mathf.Max(0f, ext.x), Mathf.Max(0f, ext.y));
            }

            float halfHeightView;
            float halfWidthView;
            if (camera != null && camera.orthographic)
            {
                halfHeightView = Mathf.Max(0f, camera.orthographicSize);
                halfWidthView = halfHeightView * Mathf.Max(0.01f, camera.aspect);
            }
            else
            {
                float fov = camera != null ? camera.fieldOfView : FallbackFovDegrees;
                float aspect = camera != null ? Mathf.Max(0.01f, camera.aspect) : FallbackAspect;
                halfHeightView = Mathf.Max(0.1f, distance) * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
                halfWidthView = halfHeightView * aspect;
            }

            float sinPitch = Mathf.Max(0.25f, Mathf.Sin(Mathf.Clamp(pitchAngle, 5f, 89f) * Mathf.Deg2Rad));
            float viewportX = Mathf.Clamp(settings.ViewportSize.x, 0.01f, 0.95f);
            float viewportY = Mathf.Clamp(settings.ViewportSize.y, 0.01f, 0.95f);

            float halfW = halfWidthView * viewportX;
            float halfD = (halfHeightView * viewportY) / sinPitch;

            if (settings.Shape == CameraDeadZoneShape.Circle)
            {
                float r = Mathf.Min(halfW, halfD);
                return new Vector2(r, r);
            }

            return new Vector2(halfW, halfD);
        }

        /// <summary>
        /// 解析硬边界水平半宽/半深（圆形模式返回 (hardRadius, hardRadius)）。
        /// </summary>
        public static Vector2 ResolveHardBoundsHalfExtentsXZ(
            CameraDeadZoneSettings settings,
            Vector2 deadZoneHalfExtents)
        {
            if (settings == null)
            {
                return deadZoneHalfExtents;
            }

            if (settings.Shape == CameraDeadZoneShape.Circle)
            {
                float r = Mathf.Max(0f, deadZoneHalfExtents.x) + Mathf.Max(0f, settings.HardBoundsRadiusPadding);
                return new Vector2(r, r);
            }

            Vector2 padding = settings.HardBoundsPaddingXZ;
            return new Vector2(
                Mathf.Max(0f, deadZoneHalfExtents.x) + Mathf.Max(0f, padding.x),
                Mathf.Max(0f, deadZoneHalfExtents.y) + Mathf.Max(0f, padding.y));
        }

        /// <summary>
        /// 计算当前帧死区锚点。目标在死区内时严格返回原 <paramref name="currentAnchor"/>，确保静止零漂移。
        /// </summary>
        public static CameraDeadZoneEvaluation EvaluateAnchor(
            Vector3 currentAnchor,
            Vector3 targetFocus,
            Quaternion planarYawRotation,
            CameraDeadZoneSettings settings,
            Camera camera,
            float distance,
            float pitchAngle)
        {
            if (settings == null || !settings.Enabled)
            {
                return new CameraDeadZoneEvaluation(
                    anchorPoint: targetFocus,
                    localOffsetXZ: Vector2.zero,
                    halfExtentsXZ: Vector2.zero,
                    isTargetOutsideDeadZone: false,
                    normalizedDistance: 0f);
            }

            Vector2 halfExtents = ResolveHalfExtentsXZ(settings, camera, distance, pitchAngle);
            Vector3 planarRight = planarYawRotation * Vector3.right;
            Vector3 planarForward = planarYawRotation * Vector3.forward;

            Vector3 delta = targetFocus - currentAnchor;
            float localX = Vector3.Dot(delta, planarRight);
            float localZ = Vector3.Dot(delta, planarForward);
            float localY = delta.y;
            Vector2 localOffsetXZ = new Vector2(localX, localZ);

            float excessX = 0f;
            float excessZ = 0f;
            float excessY = 0f;
            float normalizedDistXZ;

            if (settings.Shape == CameraDeadZoneShape.Circle)
            {
                float radius = halfExtents.x;
                float dist = Mathf.Sqrt(localX * localX + localZ * localZ);
                if (radius > ZeroExtentEpsilon)
                {
                    normalizedDistXZ = dist / radius;
                }
                else
                {
                    normalizedDistXZ = dist > ZeroExtentEpsilon ? float.PositiveInfinity : 0f;
                }

                if (dist > radius)
                {
                    if (dist > ZeroExtentEpsilon)
                    {
                        float excess = dist - radius;
                        float invDist = 1f / dist;
                        excessX = localX * invDist * excess;
                        excessZ = localZ * invDist * excess;
                    }
                    else
                    {
                        excessX = localX;
                        excessZ = localZ;
                    }
                }
            }
            else
            {
                float halfW = halfExtents.x;
                float halfD = halfExtents.y;

                if (localX > halfW)
                {
                    excessX = localX - halfW;
                }
                else if (localX < -halfW)
                {
                    excessX = localX + halfW;
                }

                if (localZ > halfD)
                {
                    excessZ = localZ - halfD;
                }
                else if (localZ < -halfD)
                {
                    excessZ = localZ + halfD;
                }

                float normX = halfW > ZeroExtentEpsilon
                    ? Mathf.Abs(localX) / halfW
                    : (Mathf.Abs(localX) > ZeroExtentEpsilon ? float.PositiveInfinity : 0f);
                float normZ = halfD > ZeroExtentEpsilon
                    ? Mathf.Abs(localZ) / halfD
                    : (Mathf.Abs(localZ) > ZeroExtentEpsilon ? float.PositiveInfinity : 0f);
                normalizedDistXZ = Mathf.Max(normX, normZ);
            }

            float verticalHalf = Mathf.Max(0f, settings.VerticalHalfExtent);
            float normalizedDistY = verticalHalf > ZeroExtentEpsilon
                ? Mathf.Abs(localY) / verticalHalf
                : (Mathf.Abs(localY) > ZeroExtentEpsilon ? float.PositiveInfinity : 0f);

            if (localY > verticalHalf)
            {
                excessY = localY - verticalHalf;
            }
            else if (localY < -verticalHalf)
            {
                excessY = localY + verticalHalf;
            }

            bool isOutside = excessX != 0f || excessZ != 0f || excessY != 0f;
            Vector3 newAnchor = isOutside
                ? currentAnchor + planarRight * excessX + planarForward * excessZ + Vector3.up * excessY
                : currentAnchor;

            float normalizedDistance = Mathf.Max(normalizedDistXZ, normalizedDistY);

            return new CameraDeadZoneEvaluation(
                anchorPoint: newAnchor,
                localOffsetXZ: localOffsetXZ,
                halfExtentsXZ: halfExtents,
                isTargetOutsideDeadZone: isOutside,
                normalizedDistance: normalizedDistance);
        }

        /// <summary>
        /// 将平滑后的焦点钳位在硬边界内，避免高速位移时目标脱离屏幕，并清除超界方向的平滑惯性速度。
        /// </summary>
        public static Vector3 ClampAnchorToHardBounds(
            Vector3 smoothedAnchor,
            Vector3 targetFocus,
            Quaternion planarYawRotation,
            CameraDeadZoneSettings settings,
            Vector2 deadZoneHalfExtents,
            ref Vector3 smoothVelocity)
        {
            if (settings == null || !settings.Enabled || !settings.EnableHardBounds)
            {
                return smoothedAnchor;
            }

            Vector2 hardHalf = ResolveHardBoundsHalfExtentsXZ(settings, deadZoneHalfExtents);
            Vector3 planarRight = planarYawRotation * Vector3.right;
            Vector3 planarForward = planarYawRotation * Vector3.forward;

            Vector3 delta = targetFocus - smoothedAnchor;
            float localX = Vector3.Dot(delta, planarRight);
            float localZ = Vector3.Dot(delta, planarForward);

            if (settings.Shape == CameraDeadZoneShape.Circle)
            {
                float hardRadius = hardHalf.x;
                float dist = Mathf.Sqrt(localX * localX + localZ * localZ);
                if (dist > hardRadius && dist > ZeroExtentEpsilon)
                {
                    float invDist = 1f / dist;
                    float excess = dist - hardRadius;
                    Vector3 pushDir = planarRight * (localX * invDist) + planarForward * (localZ * invDist);
                    smoothedAnchor += pushDir * excess;

                    float velAlongPush = Vector3.Dot(smoothVelocity, pushDir);
                    smoothVelocity -= pushDir * velAlongPush;
                }

                return smoothedAnchor;
            }

            float hardHalfW = hardHalf.x;
            float hardHalfD = hardHalf.y;
            bool clampedX = false;
            bool clampedZ = false;

            if (localX > hardHalfW)
            {
                smoothedAnchor += planarRight * (localX - hardHalfW);
                clampedX = true;
            }
            else if (localX < -hardHalfW)
            {
                smoothedAnchor += planarRight * (localX + hardHalfW);
                clampedX = true;
            }

            if (localZ > hardHalfD)
            {
                smoothedAnchor += planarForward * (localZ - hardHalfD);
                clampedZ = true;
            }
            else if (localZ < -hardHalfD)
            {
                smoothedAnchor += planarForward * (localZ + hardHalfD);
                clampedZ = true;
            }

            if (clampedX)
            {
                float vx = Vector3.Dot(smoothVelocity, planarRight);
                smoothVelocity -= planarRight * vx;
            }

            if (clampedZ)
            {
                float vz = Vector3.Dot(smoothVelocity, planarForward);
                smoothVelocity -= planarForward * vz;
            }

            return smoothedAnchor;
        }
    }
}
