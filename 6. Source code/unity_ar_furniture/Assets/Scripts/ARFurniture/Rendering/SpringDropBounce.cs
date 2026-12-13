using UnityEngine;

namespace ARFurniture.Rendering
{
    /// <summary>
    /// Hieu ung dan hoi lo xo nhe (0.92 -> 1.00) khi vua dat mo hinh noi that 3D xuong san,
    /// tao cam giac co trong luong vat ly va tu huy component sau khi on dinh (0 chi phi CPU).
    /// </summary>
    public class SpringDropBounce : MonoBehaviour
    {
        private float m_TargetScale = 1f;
        private float m_Elapsed;
        private const float DurationSec = 0.28f;

        public static void Play(GameObject target, float targetUniformScale)
        {
            if (target == null) return;
            SpringDropBounce comp = target.GetComponent<SpringDropBounce>();
            if (comp == null) comp = target.AddComponent<SpringDropBounce>();
            comp.Begin(targetUniformScale);
        }

        public void Begin(float targetUniformScale)
        {
            m_TargetScale = Mathf.Max(0.1f, targetUniformScale);
            m_Elapsed = 0f;
            transform.localScale = Vector3.one * (m_TargetScale * 0.92f);
        }

        private void Update()
        {
            m_Elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(m_Elapsed / DurationSec);
            if (t >= 1f)
            {
                transform.localScale = Vector3.one * m_TargetScale;
                Destroy(this);
                return;
            }

            // Lo xo tat dan (damped harmonic spring tu 0.92 -> vuot nhe 1.022 -> 1.00)
            float decay = Mathf.Exp(-7.5f * t);
            float osc = Mathf.Cos(13.5f * t);
            float factor = 1f - 0.08f * decay * osc;
            transform.localScale = Vector3.one * (m_TargetScale * factor);
        }
    }
}

