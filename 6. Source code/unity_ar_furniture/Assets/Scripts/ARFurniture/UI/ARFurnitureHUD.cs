using UnityEngine;
using ARFurniture.Experiment;
using ARFurniture.Measurement;
using ARFurniture.Placement;
using ARFurniture.Tracking;

namespace ARFurniture.UI
{
    /// <summary>
    /// Giao dien dieu khien di dong (v2):
    /// - Hien thi Rolling FPS, 1% low, Solver ms, RAM MB va banner huong dan quet ARSession.
    /// - Chuyen 3 che do A/B/C, mo hinh phong S (ve goc phong / vung cam / lan di), AR Ruler (co chon groundtruth).
    /// - Dieu khien dat do, chon lai & xoa mon chon, xoay tinh (+-1 / +-15 do), ghi log CSV.
    /// </summary>
    public class ARFurnitureHUD : MonoBehaviour
    {
        [SerializeField] private FurniturePlacementController placementController;
        [SerializeField] private ExperimentModeSwitcher modeSwitcher;
        [SerializeField] private ExperimentMetricsLogger metricsLogger;
        [SerializeField] private ARRulerController arRuler;
        [SerializeField] private RoomModelBuilder roomModel;

        private bool m_FineRotateMode;
        private GUIStyle m_BoxStyle;
        private GUIStyle m_WarnBoxStyle;
        private GUIStyle m_BtnStyle;
        private GUIStyle m_LabelStyle;

        private void Awake()
        {
            if (placementController == null) placementController = FindAnyObjectByType<FurniturePlacementController>();
            if (modeSwitcher == null) modeSwitcher = FindAnyObjectByType<ExperimentModeSwitcher>();
            if (metricsLogger == null) metricsLogger = FindAnyObjectByType<ExperimentMetricsLogger>();
            if (arRuler == null) arRuler = FindAnyObjectByType<ARRulerController>();
            if (roomModel == null) roomModel = FindAnyObjectByType<RoomModelBuilder>();
        }

        private void OnGUI()
        {
            InitStyles();

            float w = Screen.width;
            float h = Screen.height;
            float pad = Mathf.Max(10f, w * 0.018f);
            float btnH = Mathf.Clamp(h * 0.052f, 48f, 88f);
            float gap = 8f;

            // Thanh trang thai phia tren
            Rect topRect = new Rect(pad, pad, w - 2f * pad, btnH * 1.55f);
            GUI.Box(topRect, GUIContent.none, m_BoxStyle);

            string modeTxt = modeSwitcher != null ? modeSwitcher.GetModeDisplayName() : "-";
            float fps = metricsLogger != null ? metricsLogger.RollingFps : 0f;
            float fps1 = metricsLogger != null ? metricsLogger.ComputeFps1PercentLow() : 0f;
            float solveMs = placementController != null ? placementController.LastEvaluation.SolveTimeMs : 0f;
            float memMb = metricsLogger != null ? metricsLogger.MemoryAllocatedMB : 0f;
            string statusTxt = BuildStatusLine();

            GUI.Label(
                new Rect(topRect.x + 10f, topRect.y + 6f, topRect.width - 20f, topRect.height - 12f),
                $"{modeTxt} | FPS: {fps:F1} (1%: {fps1:F0}) | Solver: {solveMs:F2}ms | RAM: {memMb:F0}MB\n{statusTxt}",
                m_LabelStyle);

            // Banner huong dan quet theo ARSession.state / notTrackingReason
            string guide = FurniturePlacementController.GetTrackingGuidanceText();
            if (!string.IsNullOrEmpty(guide))
            {
                Rect warnRect = new Rect(pad, topRect.yMax + 6f, w - 2f * pad, btnH * 0.85f);
                GUI.Box(warnRect, guide, m_WarnBoxStyle);
            }

            // Cum nut phia duoi (3 hang gon nhe)
            float row3Y = h - pad - btnH;
            float row2Y = row3Y - btnH - gap;
            float row1Y = row2Y - btnH - gap;

            // Hang 1: Mode A, Mode B, Mode C, Phong S, AR Ruler (5 cot)
            float c5 = (w - 2f * pad - 4f * gap) / 5f;
            if (GUI.Button(new Rect(pad, row1Y, c5, btnH), "Mode A", m_BtnStyle))
                modeSwitcher?.SetMode(ExperimentMode.BaselineA);
            if (GUI.Button(new Rect(pad + (c5 + gap), row1Y, c5, btnH), "Mode B", m_BtnStyle))
                modeSwitcher?.SetMode(ExperimentMode.ProposedB);
            if (GUI.Button(new Rect(pad + 2f * (c5 + gap), row1Y, c5, btnH), "Mode C", m_BtnStyle))
                modeSwitcher?.SetMode(ExperimentMode.ProposedC);

            string roomLabel = (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.RoomSetup)
                ? "Thoat S" : "Phong S";
            if (GUI.Button(new Rect(pad + 3f * (c5 + gap), row1Y, c5, btnH), roomLabel, m_BtnStyle))
                modeSwitcher?.ToggleRoomSetupTool();

            string rulerLabel = (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.ARRuler)
                ? "Thoat Do" : "Ruler";
            if (GUI.Button(new Rect(pad + 4f * (c5 + gap), row1Y, c5, btnH), rulerLabel, m_BtnStyle))
                modeSwitcher?.ToggleRulerTool();

            // Hang 2 & 3 theo cong cu dang mo
            if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.ARRuler)
            {
                DrawRulerButtons(pad, w, row2Y, row3Y, btnH, gap);
            }
            else if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.RoomSetup)
            {
                DrawRoomSetupButtons(pad, w, row2Y, row3Y, btnH, gap);
            }
            else
            {
                DrawPlacementButtons(pad, w, row2Y, row3Y, btnH, gap);
            }
        }

        private void DrawPlacementButtons(float pad, float w, float row2Y, float row3Y, float btnH, float gap)
        {
            float c4 = (w - 2f * pad - 3f * gap) / 4f;
            float rotStep = m_FineRotateMode ? 1f : 15f;
            bool hasSel = placementController != null && placementController.HasSelectedPlacedItem;

            // Hang 2: Chinh goc xoay tinh/tho + Undo / Xoa mon chon
            if (GUI.Button(new Rect(pad, row2Y, c4, btnH), $"-{rotStep:F0}°", m_BtnStyle))
                placementController?.RotateActiveItem(-rotStep);
            if (GUI.Button(new Rect(pad + (c4 + gap), row2Y, c4, btnH), $"+{rotStep:F0}°", m_BtnStyle))
                placementController?.RotateActiveItem(rotStep);
            if (GUI.Button(new Rect(pad + 2f * (c4 + gap), row2Y, c4, btnH), m_FineRotateMode ? "Buoc 1°" : "Buoc 15°", m_BtnStyle))
                m_FineRotateMode = !m_FineRotateMode;

            if (hasSel)
            {
                if (GUI.Button(new Rect(pad + 3f * (c4 + gap), row2Y, c4, btnH), "Xoa chon", m_BtnStyle))
                    placementController?.DeleteSelectedPlacedItem();
            }
            else
            {
                if (GUI.Button(new Rect(pad + 3f * (c4 + gap), row2Y, c4, btnH), "Undo", m_BtnStyle))
                    placementController?.UndoLastPlaced();
            }

            // Hang 3: Doi do, Bat goc / Bo chon, Dat do, Bat dau do / Luu Log
            if (GUI.Button(new Rect(pad, row3Y, c4, btnH), "Doi do", m_BtnStyle))
                placementController?.SelectNextFurniture();

            if (hasSel)
            {
                if (GUI.Button(new Rect(pad + (c4 + gap), row3Y, c4, btnH), "Bo chon", m_BtnStyle))
                    placementController?.DeselectPlacedItem();
            }
            else
            {
                string snapTxt = (placementController != null && placementController.AngleSnapEnabled) ? "Snap: ON" : "Snap: OFF";
                if (GUI.Button(new Rect(pad + (c4 + gap), row3Y, c4, btnH), snapTxt, m_BtnStyle))
                    placementController?.ToggleAngleSnap();
            }

            string confirmTxt = hasSel ? "Xong" : "Dat do";
            if (GUI.Button(new Rect(pad + 2f * (c4 + gap), row3Y, c4, btnH), confirmTxt, m_BtnStyle))
                placementController?.ConfirmCurrentPlacement();

            string trialBtn = (metricsLogger != null && metricsLogger.IsTrialRunning) ? "Luu Log" : "Bat dau do";
            if (GUI.Button(new Rect(pad + 3f * (c4 + gap), row3Y, c4, btnH), trialBtn, m_BtnStyle))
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

        private void DrawRoomSetupButtons(float pad, float w, float row2Y, float row3Y, float btnH, float gap)
        {
            float c3 = (w - 2f * pad - 2f * gap) / 3f;

            // Hang 2: Chon loai thao tac ve phong S
            if (GUI.Button(new Rect(pad, row2Y, c3, btnH), "1. Goc phong", m_BtnStyle))
                modeSwitcher?.SetRoomStep(RoomSetupStep.RoomCorners);
            if (GUI.Button(new Rect(pad + (c3 + gap), row2Y, c3, btnH), "2. Vung cam", m_BtnStyle))
                modeSwitcher?.SetRoomStep(RoomSetupStep.ForbiddenZone);
            if (GUI.Button(new Rect(pad + 2f * (c3 + gap), row2Y, c3, btnH), "3. Lan di 0.9m", m_BtnStyle))
                modeSwitcher?.SetRoomStep(RoomSetupStep.WalkwayLane);

            // Hang 3: Dong da giac, Xoa S, Quay lai dat do
            if (GUI.Button(new Rect(pad, row3Y, c3, btnH), "Dong phong", m_BtnStyle))
                roomModel?.CloseRoomPolygon();
            if (GUI.Button(new Rect(pad + (c3 + gap), row3Y, c3, btnH), "Xoa phong S", m_BtnStyle))
                roomModel?.ClearAllRoomData();
            if (GUI.Button(new Rect(pad + 2f * (c3 + gap), row3Y, c3, btnH), "Xong -> Dat do", m_BtnStyle))
                modeSwitcher?.SetTool(InteractionTool.FurniturePlacement);
        }

        private void DrawRulerButtons(float pad, float w, float row2Y, float row3Y, float btnH, float gap)
        {
            float c2 = (w - 2f * pad - gap) / 2f;
            float gt = arRuler != null ? arRuler.SelectedGroundtruthMeters : 1.0f;

            if (GUI.Button(new Rect(pad, row2Y, w - 2f * pad, btnH), $"Moc chuan Groundtruth: {gt:F2} m (Cham de doi)", m_BtnStyle))
                arRuler?.CycleGroundtruthPreset();

            if (GUI.Button(new Rect(pad, row3Y, c2, btnH), "Xoa doan do", m_BtnStyle))
                arRuler?.ClearMeasurement();
            if (GUI.Button(new Rect(pad + c2 + gap, row3Y, c2, btnH), "Quay lai dat do", m_BtnStyle))
                modeSwitcher?.SetTool(InteractionTool.FurniturePlacement);
        }

        private string BuildStatusLine()
        {
            if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.ARRuler)
            {
                if (arRuler != null && arRuler.HasMeasurement)
                {
                    string src = arRuler.LastUsedDepthApi ? "Depth API" : "Raycast";
                    return $"Ruler: {arRuler.LastDistanceMeters * 100f:F1} cm | Chuan: {arRuler.SelectedGroundtruthMeters * 100f:F0} cm | Sai so: {arRuler.LastErrorCm:F1} cm [{src}]";
                }
                return "AR Ruler: Cham 2 diem tren san/vat de do khoang cach";
            }

            if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.RoomSetup)
            {
                int corners = roomModel != null ? roomModel.RoomCornerCount : 0;
                int obs = roomModel != null ? roomModel.StaticObstacleCount : 0;
                string closed = (roomModel != null && roomModel.IsRoomClosed) ? "Da dong" : "Chua dong";
                string stepTxt = modeSwitcher.CurrentRoomStep switch
                {
                    RoomSetupStep.RoomCorners => "Cham cac goc san -> bam Dong phong",
                    RoomSetupStep.ForbiddenZone => "Cham 2 goc cheo quanh do that",
                    _ => "Cham 2 diem tao lan di 0.9m"
                };
                return $"Phong S ({closed}, {corners} goc, {obs} vung cam/lan): {stepTxt}";
            }

            if (placementController == null) return "";
            var ev = placementController.LastEvaluation;
            string item = placementController.CurrentItemName;
            string validity;
            if (!placementController.HasPreviewTarget && !placementController.HasSelectedPlacedItem)
                validity = "Dang quet mat san...";
            else if (!ev.IsValid)
            {
                if (ev.HasRealObstacleCollision) validity = "VA CHAM VUNG CAM/VAT THAT";
                else if (ev.HasVirtualCollision) validity = "VA CHAM DO AO (Khoa dat)";
                else if (ev.IsOutOfBounds) validity = "VUOT BIEN PHONG (Khoa dat)";
                else validity = "SAI BE MAT DO";
            }
            else if (ev.WasWallSnapped)
                validity = "HOP LE (Tu hut sat tuong)";
            else if (ev.WasAutoSnapped)
                validity = "HOP LE (Tu hut vi tri)";
            else
                validity = "HOP LE";

            string roomTag = (roomModel != null && roomModel.IsRoomClosed) ? "B_room" : "ARPlane";
            return $"Mon: {item} | Da dat: {placementController.PlacedCount} | Bien: {roomTag} | {validity}";
        }

        private void InitStyles()
        {
            if (m_BoxStyle != null) return;
            int fontSize = Mathf.Clamp(Screen.width / 36, 18, 34);

            m_BoxStyle = new GUIStyle(GUI.skin.box);
            m_WarnBoxStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = fontSize,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(1f, 0.90f, 0.25f, 1f) }
            };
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
