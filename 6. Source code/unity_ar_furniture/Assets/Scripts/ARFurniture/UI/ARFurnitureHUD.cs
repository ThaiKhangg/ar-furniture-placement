using UnityEngine;
using ARFurniture.Experiment;
using ARFurniture.Measurement;
using ARFurniture.Placement;

namespace ARFurniture.UI
{
    /// <summary>
    /// Giao dien dieu khien gon nhe tren man hinh di dong cho phep chon che do A/B/C,
    /// doi mon do, xoay, dat, bat thuoc AR Ruler va bat/tat phien ghi log CSV.
    /// </summary>
    public class ARFurnitureHUD : MonoBehaviour
    {
        [SerializeField] private FurniturePlacementController placementController;
        [SerializeField] private ExperimentModeSwitcher modeSwitcher;
        [SerializeField] private ExperimentMetricsLogger metricsLogger;
        [SerializeField] private ARRulerController arRuler;

        private GUIStyle m_BoxStyle;
        private GUIStyle m_BtnStyle;
        private GUIStyle m_LabelStyle;

        private void Awake()
        {
            if (placementController == null) placementController = FindAnyObjectByType<FurniturePlacementController>();
            if (modeSwitcher == null) modeSwitcher = FindAnyObjectByType<ExperimentModeSwitcher>();
            if (metricsLogger == null) metricsLogger = FindAnyObjectByType<ExperimentMetricsLogger>();
            if (arRuler == null) arRuler = FindAnyObjectByType<ARRulerController>();
        }

        private void OnGUI()
        {
            InitStyles();

            float w = Screen.width;
            float h = Screen.height;
            float pad = Mathf.Max(12f, w * 0.02f);
            float btnH = Mathf.Clamp(h * 0.055f, 52f, 96f);

            // Thanh thong tin phia tren: Mode, FPS, Solver time, trang thai va cham
            Rect topRect = new Rect(pad, pad, w - 2f * pad, btnH * 1.45f);
            GUI.Box(topRect, GUIContent.none, m_BoxStyle);

            string modeTxt = modeSwitcher != null ? modeSwitcher.GetModeDisplayName() : "-";
            float fps = metricsLogger != null ? metricsLogger.CurrentFps : 0f;
            float solveMs = placementController != null ? placementController.LastEvaluation.SolveTimeMs : 0f;
            string statusTxt = BuildStatusLine();

            GUI.Label(
                new Rect(topRect.x + 12f, topRect.y + 8f, topRect.width - 24f, topRect.height - 16f),
                $"Che do: {modeTxt} | FPS: {fps:F1} | Solver: {solveMs:F2} ms\n{statusTxt}",
                m_LabelStyle);

            // Cum nut dieu khien phia duoi
            float row2Y = h - pad - btnH;
            float row1Y = row2Y - btnH - 10f;
            float colW = (w - 2f * pad - 30f) / 4f;

            // Hang 1: Chuyen che do A/B/C va thuoc AR Ruler
            if (GUI.Button(new Rect(pad, row1Y, colW, btnH), "Mode A", m_BtnStyle))
                modeSwitcher?.SetMode(ExperimentMode.BaselineA);
            if (GUI.Button(new Rect(pad + (colW + 10f), row1Y, colW, btnH), "Mode B", m_BtnStyle))
                modeSwitcher?.SetMode(ExperimentMode.ProposedB);
            if (GUI.Button(new Rect(pad + 2f * (colW + 10f), row1Y, colW, btnH), "Mode C", m_BtnStyle))
                modeSwitcher?.SetMode(ExperimentMode.ProposedC);

            string rulerLabel = (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.ARRuler)
                ? "Thoat Ruler" : "AR Ruler";
            if (GUI.Button(new Rect(pad + 3f * (colW + 10f), row1Y, colW, btnH), rulerLabel, m_BtnStyle))
                modeSwitcher?.ToggleRulerTool();

            // Hang 2: Doi do, Xoay, Dat / Xoa, Ghi log Trial
            if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.ARRuler)
            {
                if (GUI.Button(new Rect(pad, row2Y, colW * 2f + 10f, btnH), "Xoa doan do", m_BtnStyle))
                    arRuler?.ClearMeasurement();
                if (GUI.Button(new Rect(pad + 2f * (colW + 10f), row2Y, colW * 2f + 10f, btnH), "Quay lai dat do", m_BtnStyle))
                    modeSwitcher.SetTool(InteractionTool.FurniturePlacement);
            }
            else
            {
                if (GUI.Button(new Rect(pad, row2Y, colW, btnH), "Doi do", m_BtnStyle))
                    placementController?.SelectNextFurniture();
                if (GUI.Button(new Rect(pad + (colW + 10f), row2Y, colW, btnH), "Xoay +15°", m_BtnStyle))
                    placementController?.RotatePreview(15f);
                if (GUI.Button(new Rect(pad + 2f * (colW + 10f), row2Y, colW, btnH), "Dat do", m_BtnStyle))
                    placementController?.ConfirmCurrentPlacement();

                string trialBtn = (metricsLogger != null && metricsLogger.IsTrialRunning) ? "Luu Log" : "Bat dau do";
                if (GUI.Button(new Rect(pad + 3f * (colW + 10f), row2Y, colW, btnH), trialBtn, m_BtnStyle))
                {
                    if (metricsLogger != null && modeSwitcher != null)
                    {
                        if (metricsLogger.IsTrialRunning)
                            metricsLogger.EndTrialAndSave(modeSwitcher.CurrentMode);
                        else
                        {
                            placementController?.ClearAllPlaced();
                            metricsLogger.StartTrial();
                        }
                    }
                }
            }
        }

        private string BuildStatusLine()
        {
            if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.ARRuler)
            {
                if (arRuler != null && arRuler.HasMeasurement)
                {
                    string src = arRuler.LastUsedDepthApi ? "Depth API" : "Raycast";
                    return $"AR Ruler: {arRuler.LastDistanceMeters * 100f:F1} cm ({arRuler.LastDistanceMeters:F2} m) [{src}]";
                }
                return "AR Ruler: Cham 2 diem tren man hinh de do khoang cach";
            }

            if (placementController == null) return "";
            var ev = placementController.LastEvaluation;
            string item = placementController.CurrentItemName;
            string validity = !placementController.HasPreviewTarget
                ? "Dang quet mat san..."
                : (!ev.IsValid
                    ? (ev.HasCollision ? "VA CHAM (Khoa dat)" : "VUOT BIEN SAN (Khoa dat)")
                    : (ev.WasAutoSnapped ? "HOP LE (Tu hut dinh)" : "HOP LE"));

            return $"Mon: {item} | Da dat: {placementController.PlacedCount} | {validity}";
        }

        private void InitStyles()
        {
            if (m_BoxStyle != null) return;
            int fontSize = Mathf.Clamp(Screen.width / 32, 20, 38);

            m_BoxStyle = new GUIStyle(GUI.skin.box);
            m_LabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = fontSize,
                wordWrap = true,
                normal = { textColor = Color.white }
            };
            m_BtnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = fontSize,
                fontStyle = FontStyle.Bold
            };
        }
    }
}

