using System.Collections.Generic;
using UnityEngine;
using ARFurniture.Experiment;
using ARFurniture.Measurement;
using ARFurniture.Placement;
using ARFurniture.Tracking;

namespace ARFurniture.UI
{
    /// <summary>
    /// Giao dien dieu khien di dong (v3 - tieng Viet co dau day du):
    /// - Su dung font TrueType DejaVuSans (ho tro day du dau tieng Viet) + ho tro Screen.safeArea.
    /// - Phan mau trang thai ro rang (xanh la = hop le, xanh lam = tu hut, do = bi chan / va cham vat that).
    /// - Bang chon truc tiep 6 mau noi that (Danh muc) thay cho nut bam lap vong.
    /// - Nut chinh kich thuoc Nho - / 1:1 / Lon + (50%..180%) va xoay tinh 1 do / 15 do ngay tren thanh duoi.
    /// </summary>
    public class ARFurnitureHUD : MonoBehaviour
    {
        [SerializeField] private FurniturePlacementController placementController;
        [SerializeField] private ExperimentModeSwitcher modeSwitcher;
        [SerializeField] private ExperimentMetricsLogger metricsLogger;
        [SerializeField] private ARRulerController arRuler;
        [SerializeField] private RoomModelBuilder roomModel;

        private bool m_FineRotateMode;
        private bool m_ShowCatalogDrawer;

        private Font m_RegularFont;
        private Font m_BoldFont;
        private readonly List<Texture2D> m_CreatedTextures = new List<Texture2D>();

        private GUIStyle m_CardStyle;
        private GUIStyle m_DockStyle;
        private GUIStyle m_DrawerStyle;
        private GUIStyle m_WarnBoxStyle;
        private GUIStyle m_HeaderStyle;
        private GUIStyle m_MetaStyle;
        private GUIStyle m_StatusStyle;
        private GUIStyle m_DrawerTitleStyle;

        private GUIStyle m_BtnNormal;
        private GUIStyle m_BtnDisabled;
        private GUIStyle m_BtnActive;
        private GUIStyle m_BtnPrimary;
        private GUIStyle m_BtnDanger;
        private GUIStyle m_BtnRecording;
        private GUIStyle m_BtnCatalogItem;
        private GUIStyle m_BtnCatalogItemSelected;

        private int m_LastFontSize = -1;

        private void Awake()
        {
            if (placementController == null) placementController = FindAnyObjectByType<FurniturePlacementController>();
            if (modeSwitcher == null) modeSwitcher = FindAnyObjectByType<ExperimentModeSwitcher>();
            if (metricsLogger == null) metricsLogger = FindAnyObjectByType<ExperimentMetricsLogger>();
            if (arRuler == null) arRuler = FindAnyObjectByType<ARRulerController>();
            if (roomModel == null) roomModel = FindAnyObjectByType<RoomModelBuilder>();

            m_RegularFont = Resources.Load<Font>("Fonts/DejaVuSans");
            m_BoldFont = Resources.Load<Font>("Fonts/DejaVuSans-Bold");
            if (m_BoldFont == null) m_BoldFont = m_RegularFont;
        }

        private void OnDestroy()
        {
            for (int i = 0; i < m_CreatedTextures.Count; i++)
            {
                if (m_CreatedTextures[i] != null)
                    Destroy(m_CreatedTextures[i]);
            }
            m_CreatedTextures.Clear();
        }

        private void OnGUI()
        {
            InitOrUpdateStyles();

            float w = Screen.width;
            float h = Screen.height;
            Rect safe = Screen.safeArea;
            float safeTop = Mathf.Max(8f, h - safe.yMax);
            float safeBottom = Mathf.Max(8f, safe.yMin);
            float safeLeft = Mathf.Max(0f, safe.xMin);
            float safeRight = Mathf.Max(0f, w - safe.xMax);

            float pad = Mathf.Max(10f, w * 0.020f);
            float usableX = safeLeft + pad;
            float usableW = Mathf.Max(220f, w - safeLeft - safeRight - 2f * pad);
            float btnH = Mathf.Clamp(h * 0.054f, 52f, 92f);
            float gap = Mathf.Clamp(w * 0.010f, 6f, 12f);

            // === 1. THE TRANG THAI PHIA TREN ===
            float topCardH = Mathf.Clamp(h * 0.125f, 118f, 185f);
            Rect topRect = new Rect(usableX, safeTop + 6f, usableW, topCardH);
            GUI.Box(topRect, GUIContent.none, m_CardStyle);

            DrawTopStatusContent(topRect);

            // Banner huong dan quet ARSession (neu co canh bao)
            float topBlockedBottom = topRect.yMax + 6f;
            string guide = FurniturePlacementController.GetTrackingGuidanceText();
            if (!string.IsNullOrEmpty(guide))
            {
                float warnH = Mathf.Clamp(btnH * 0.78f, 44f, 68f);
                Rect warnRect = new Rect(usableX, topRect.yMax + 6f, usableW, warnH);
                GUI.Box(warnRect, guide, m_WarnBoxStyle);
                topBlockedBottom = warnRect.yMax + 6f;
            }

            // === 2. THANH DIEU KHIEN PHIA DUOI (3 HANG) ===
            float dockPad = 8f;
            float dockHeight = btnH * 3f + gap * 2f + dockPad * 2f;
            float dockTopY = h - safeBottom - dockHeight - 4f;
            Rect dockRect = new Rect(usableX - 4f, dockTopY, usableW + 8f, dockHeight);
            GUI.Box(dockRect, GUIContent.none, m_DockStyle);

            float row1Y = dockTopY + dockPad;
            float row2Y = row1Y + btnH + gap;
            float row3Y = row2Y + btnH + gap;

            // Dong bo vung chan raycast cho FurniturePlacementController
            if (placementController != null)
            {
                placementController.HudTopBlockedHeightPx = topBlockedBottom + 8f;
                placementController.HudBottomBlockedHeightPx = (h - dockTopY) + 8f;
                placementController.BlockWorldInput = m_ShowCatalogDrawer;
            }

            // Hang 1: 3 che do thu nghiem + Phong S + Thuoc do
            DrawTopModeRow(usableX, usableW, row1Y, btnH, gap);

            // Hang 2 & 3 theo cong cu hien tai
            if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.ARRuler)
            {
                m_ShowCatalogDrawer = false;
                DrawRulerButtons(usableX, usableW, row2Y, row3Y, btnH, gap);
            }
            else if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.RoomSetup)
            {
                m_ShowCatalogDrawer = false;
                DrawRoomSetupButtons(usableX, usableW, row2Y, row3Y, btnH, gap);
            }
            else
            {
                DrawPlacementButtons(usableX, usableW, row2Y, row3Y, btnH, gap);
            }

            // === 3. BANG CHON DANH MUC TRUC TIEP (6 MAU) ===
            if (m_ShowCatalogDrawer && placementController != null)
            {
                DrawCatalogDrawer(usableX, usableW, dockTopY - gap, btnH, gap);
            }
        }

        private void DrawTopStatusContent(Rect topRect)
        {
            string modeTxt = modeSwitcher != null ? modeSwitcher.GetModeDisplayName() : "-";
            float fps = metricsLogger != null ? metricsLogger.RollingFps : 0f;
            float fps1 = metricsLogger != null ? metricsLogger.ComputeFps1PercentLow() : 0f;
            float solveMs = placementController != null ? placementController.LastEvaluation.SolveTimeMs : 0f;
            int realObs = (placementController != null ? placementController.AutoDetectedRealObstacleCount : 0)
                        + (roomModel != null ? roomModel.StaticObstacleCount : 0);
            string sensorTag = (placementController != null && placementController.IsDepthApiLive) ? "Depth" : "PC";

            float lineH = (topRect.height - 14f) / 3f;
            Rect r1 = new Rect(topRect.x + 12f, topRect.y + 6f, topRect.width - 24f, lineH);
            Rect r2 = new Rect(topRect.x + 12f, r1.yMax, topRect.width - 24f, lineH);
            Rect r3 = new Rect(topRect.x + 12f, r2.yMax, topRect.width - 24f, lineH + 2f);

            string line1 = $"{modeTxt} | FPS: {fps:F0} (1%: {fps1:F0}) | {solveMs:F1}ms | Đồ thật: {realObs} [{sensorTag}]";
            GUI.Label(r1, line1, m_HeaderStyle);

            string line2 = BuildItemInfoLine();
            GUI.Label(r2, line2, m_MetaStyle);

            string line3 = BuildValidityStatusLine(out Color statusCol);
            m_StatusStyle.normal.textColor = statusCol;
            GUI.Label(r3, line3, m_StatusStyle);
        }

        private void DrawTopModeRow(float x, float w, float y, float btnH, float gap)
        {
            float c5 = (w - 4f * gap) / 5f;
            bool inPlace = modeSwitcher == null || modeSwitcher.CurrentTool == InteractionTool.FurniturePlacement;
            ExperimentMode curMode = modeSwitcher != null ? modeSwitcher.CurrentMode : ExperimentMode.ProposedC;

            GUIStyle stA = (inPlace && curMode == ExperimentMode.BaselineA) ? m_BtnActive : m_BtnNormal;
            GUIStyle stB = (inPlace && curMode == ExperimentMode.ProposedB) ? m_BtnActive : m_BtnNormal;
            GUIStyle stC = (inPlace && curMode == ExperimentMode.ProposedC) ? m_BtnActive : m_BtnNormal;

            if (GUI.Button(new Rect(x, y, c5, btnH), "A: Tự do", stA))
            {
                modeSwitcher?.SetTool(InteractionTool.FurniturePlacement);
                modeSwitcher?.SetMode(ExperimentMode.BaselineA);
            }
            if (GUI.Button(new Rect(x + (c5 + gap), y, c5, btnH), "B: Chặn", stB))
            {
                modeSwitcher?.SetTool(InteractionTool.FurniturePlacement);
                modeSwitcher?.SetMode(ExperimentMode.ProposedB);
            }
            if (GUI.Button(new Rect(x + 2f * (c5 + gap), y, c5, btnH), "C: Tự hút", stC))
            {
                modeSwitcher?.SetTool(InteractionTool.FurniturePlacement);
                modeSwitcher?.SetMode(ExperimentMode.ProposedC);
            }

            bool isRoom = modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.RoomSetup;
            if (GUI.Button(new Rect(x + 3f * (c5 + gap), y, c5, btnH), isRoom ? "Thoát S" : "Phòng S", isRoom ? m_BtnActive : m_BtnNormal))
                modeSwitcher?.ToggleRoomSetupTool();

            bool isRuler = modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.ARRuler;
            if (GUI.Button(new Rect(x + 4f * (c5 + gap), y, c5, btnH), isRuler ? "Thoát Đo" : "Thước đo", isRuler ? m_BtnActive : m_BtnNormal))
                modeSwitcher?.ToggleRulerTool();
        }

        private void DrawPlacementButtons(float x, float w, float row2Y, float row3Y, float btnH, float gap)
        {
            // Hang 2 (6 nut gon): Chinh kich thuoc (Nho - / 1:1 / Lon +) va xoay (-15 / Buoc / +15)
            float c6 = (w - 5f * gap) / 6f;
            float rotStep = m_FineRotateMode ? 1f : 15f;
            bool isScale1To1 = placementController == null || placementController.IsActiveScaleDefault;
            int scalePct = placementController != null ? Mathf.RoundToInt(placementController.ActiveScale * 100f) : 100;

            bool isAtMaxScale = placementController == null || placementController.ActiveScale >= FurniturePlacementController.MaxScale - 0.005f;
            bool isAtMinScale = placementController != null && placementController.ActiveScale <= FurniturePlacementController.MinScale + 0.005f;

            if (GUI.Button(new Rect(x, row2Y, c6, btnH), "Nhỏ -", isAtMinScale ? m_BtnDisabled : m_BtnNormal))
                placementController?.AdjustActiveScale(-0.10f);

            string scaleLabel = isScale1To1 ? "1:1" : $"{scalePct}%";
            if (GUI.Button(new Rect(x + (c6 + gap), row2Y, c6, btnH), scaleLabel, isScale1To1 ? m_BtnActive : m_BtnNormal))
                placementController?.ResetActiveScaleTo1To1();

            if (GUI.Button(new Rect(x + 2f * (c6 + gap), row2Y, c6, btnH), "Lớn +", isAtMaxScale ? m_BtnDisabled : m_BtnNormal))
                placementController?.AdjustActiveScale(0.10f);

            if (GUI.Button(new Rect(x + 3f * (c6 + gap), row2Y, c6, btnH), $"-{rotStep:F0}°", m_BtnNormal))
                placementController?.RotateActiveItem(-rotStep);

            if (GUI.Button(new Rect(x + 4f * (c6 + gap), row2Y, c6, btnH), m_FineRotateMode ? "1°" : "15°", m_FineRotateMode ? m_BtnActive : m_BtnNormal))
                m_FineRotateMode = !m_FineRotateMode;

            if (GUI.Button(new Rect(x + 5f * (c6 + gap), row2Y, c6, btnH), $"+{rotStep:F0}°", m_BtnNormal))
                placementController?.RotateActiveItem(rotStep);

            // Hang 3 (4 nut chinh rong, de bam): Danh muc, Hoan tac / Xoa chon, Dat do / Xong, Bat dau do / Luu Log
            float c4 = (w - 3f * gap) / 4f;
            bool hasSel = placementController != null && placementController.HasSelectedPlacedItem;

            int catCount = placementController != null ? placementController.CatalogCount : 6;
            string catLabel = m_ShowCatalogDrawer ? "Đóng mục" : $"Danh mục ({catCount})";
            if (GUI.Button(new Rect(x, row3Y, c4, btnH), catLabel, m_ShowCatalogDrawer ? m_BtnActive : m_BtnNormal))
                m_ShowCatalogDrawer = !m_ShowCatalogDrawer;

            if (hasSel)
            {
                if (GUI.Button(new Rect(x + (c4 + gap), row3Y, c4, btnH), "Xóa chọn", m_BtnDanger))
                    placementController?.DeleteSelectedPlacedItem();

                if (GUI.Button(new Rect(x + 2f * (c4 + gap), row3Y, c4, btnH), "Xong", m_BtnPrimary))
                    placementController?.ConfirmCurrentPlacement();

                if (GUI.Button(new Rect(x + 3f * (c4 + gap), row3Y, c4, btnH), "Bỏ chọn", m_BtnNormal))
                    placementController?.DeselectPlacedItem();
            }
            else
            {
                if (GUI.Button(new Rect(x + (c4 + gap), row3Y, c4, btnH), "Hoàn tác", m_BtnNormal))
                    placementController?.UndoLastPlaced();

                bool blocked = modeSwitcher != null
                    && modeSwitcher.CurrentMode != ExperimentMode.BaselineA
                    && placementController != null
                    && placementController.HasPreviewTarget
                    && !placementController.LastEvaluation.IsValid;
                string placeLabel = blocked ? "Bị chặn" : "Đặt đồ";
                GUIStyle placeStyle = blocked ? m_BtnDanger : m_BtnPrimary;
                if (GUI.Button(new Rect(x + 2f * (c4 + gap), row3Y, c4, btnH), placeLabel, placeStyle))
                {
                    m_ShowCatalogDrawer = false;
                    placementController?.ConfirmCurrentPlacement();
                }

                bool running = metricsLogger != null && metricsLogger.IsTrialRunning;
                string trialBtn = running ? "Lưu Log" : "Bắt đầu đo";
                if (GUI.Button(new Rect(x + 3f * (c4 + gap), row3Y, c4, btnH), trialBtn, running ? m_BtnRecording : m_BtnNormal))
                {
                    if (metricsLogger != null && modeSwitcher != null)
                    {
                        if (running)
                            metricsLogger.EndTrialAndSave(modeSwitcher.CurrentMode);
                        else
                        {
                            placementController?.ClearAllPlaced();
                            placementController?.ResetActiveScaleTo1To1();
                            metricsLogger.StartTrial();
                        }
                    }
                }
            }
        }

        private void DrawCatalogDrawer(float x, float w, float bottomY, float btnH, float gap)
        {
            int count = placementController.CatalogCount;
            if (count <= 0) return;

            int cols = 2;
            int rows = Mathf.CeilToInt(count / (float)cols);
            float headerH = Mathf.Clamp(btnH * 0.72f, 40f, 62f);
            float itemH = Mathf.Clamp(btnH * 1.15f, 64f, 108f);
            float innerPad = 12f;
            float drawerH = innerPad * 2f + headerH + gap + rows * itemH + (rows - 1) * gap;
            float drawerY = Mathf.Max(Screen.height * 0.18f, bottomY - drawerH);

            Rect panelRect = new Rect(x, drawerY, w, drawerH);
            GUI.Box(panelRect, GUIContent.none, m_DrawerStyle);

            float closeW = Mathf.Clamp(w * 0.22f, 92f, 150f);
            GUI.Label(
                new Rect(panelRect.x + innerPad, panelRect.y + innerPad, panelRect.width - closeW - innerPad * 2f - gap, headerH),
                $"Chọn đồ nội thất ({count} mẫu - tỷ lệ thực 1:1)",
                m_DrawerTitleStyle);

            if (GUI.Button(new Rect(panelRect.xMax - innerPad - closeW, panelRect.y + innerPad, closeW, headerH), "Đóng", m_BtnNormal))
            {
                m_ShowCatalogDrawer = false;
                return;
            }

            float gridTop = panelRect.y + innerPad + headerH + gap;
            float cellW = (panelRect.width - innerPad * 2f - gap) / cols;

            for (int i = 0; i < count; i++)
            {
                int r = i / cols;
                int c = i % cols;
                Rect cellRect = new Rect(
                    panelRect.x + innerPad + c * (cellW + gap),
                    gridTop + r * (itemH + gap),
                    cellW,
                    itemH);

                string itemName = placementController.GetCatalogItemDisplayName(i);
                string footprint = placementController.GetCatalogItemFootprintText(i);
                bool isSel = i == placementController.SelectedIndex && !placementController.HasSelectedPlacedItem;

                if (GUI.Button(cellRect, $"{itemName}\n{footprint}", isSel ? m_BtnCatalogItemSelected : m_BtnCatalogItem))
                {
                    placementController.SelectFurnitureByIndex(i);
                    m_ShowCatalogDrawer = false;
                }
            }
        }

        private void DrawRoomSetupButtons(float x, float w, float row2Y, float row3Y, float btnH, float gap)
        {
            float c3 = (w - 2f * gap) / 3f;
            RoomSetupStep step = modeSwitcher != null ? modeSwitcher.CurrentRoomStep : RoomSetupStep.RoomCorners;

            if (GUI.Button(new Rect(x, row2Y, c3, btnH), "1. Góc phòng", step == RoomSetupStep.RoomCorners ? m_BtnActive : m_BtnNormal))
                modeSwitcher?.SetRoomStep(RoomSetupStep.RoomCorners);
            if (GUI.Button(new Rect(x + (c3 + gap), row2Y, c3, btnH), "2. Vùng cấm", step == RoomSetupStep.ForbiddenZone ? m_BtnActive : m_BtnNormal))
                modeSwitcher?.SetRoomStep(RoomSetupStep.ForbiddenZone);
            if (GUI.Button(new Rect(x + 2f * (c3 + gap), row2Y, c3, btnH), "3. Làn đi 0.9m", step == RoomSetupStep.WalkwayLane ? m_BtnActive : m_BtnNormal))
                modeSwitcher?.SetRoomStep(RoomSetupStep.WalkwayLane);

            if (GUI.Button(new Rect(x, row3Y, c3, btnH), "Đóng phòng", m_BtnPrimary))
                roomModel?.CloseRoomPolygon();
            if (GUI.Button(new Rect(x + (c3 + gap), row3Y, c3, btnH), "Xóa phòng S", m_BtnDanger))
                roomModel?.ClearAllRoomData();
            if (GUI.Button(new Rect(x + 2f * (c3 + gap), row3Y, c3, btnH), "Xong -> Đặt đồ", m_BtnNormal))
                modeSwitcher?.SetTool(InteractionTool.FurniturePlacement);
        }

        private void DrawRulerButtons(float x, float w, float row2Y, float row3Y, float btnH, float gap)
        {
            float c2 = (w - gap) / 2f;
            float gt = arRuler != null ? arRuler.SelectedGroundtruthMeters : 1.0f;

            if (GUI.Button(new Rect(x, row2Y, w, btnH), $"Mốc chuẩn Groundtruth: {gt:F2} m (Chạm để đổi)", m_BtnNormal))
                arRuler?.CycleGroundtruthPreset();

            if (GUI.Button(new Rect(x, row3Y, c2, btnH), "Xóa đoạn đo", m_BtnDanger))
                arRuler?.ClearMeasurement();
            if (GUI.Button(new Rect(x + c2 + gap, row3Y, c2, btnH), "Quay lại đặt đồ", m_BtnPrimary))
                modeSwitcher?.SetTool(InteractionTool.FurniturePlacement);
        }

        private string BuildItemInfoLine()
        {
            if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.ARRuler)
            {
                if (arRuler != null && arRuler.HasMeasurement)
                {
                    string src = arRuler.LastUsedDepthApi ? "Depth API" : "Raycast";
                    return $"Đo được: {arRuler.LastDistanceMeters * 100f:F1} cm | Chuẩn: {arRuler.SelectedGroundtruthMeters * 100f:F0} cm | Sai số: {arRuler.LastErrorCm:F1} cm [{src}]";
                }
                return "Thước đo AR: Chạm lần lượt 2 điểm trên sàn hoặc cạnh đồ vật để đo";
            }

            if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.RoomSetup)
            {
                int corners = roomModel != null ? roomModel.RoomCornerCount : 0;
                int obs = roomModel != null ? roomModel.StaticObstacleCount : 0;
                string closed = (roomModel != null && roomModel.IsRoomClosed) ? "Đã đóng biên" : "Chưa đóng biên";
                return $"Phòng S: {closed} | {corners} góc sàn | {obs} vùng cấm/làn đi thủ công";
            }

            if (placementController == null) return "";
            string item = placementController.CurrentItemName;
            int scalePct = Mathf.RoundToInt(placementController.ActiveScale * 100f);
            Vector3 dims = placementController.ActiveScaledDimensions;
            string scaleTag = placementController.IsActiveScaleDefault ? "1:1" : $"{scalePct}%";
            return $"{item} | {scaleTag} ({dims.x:F2}x{dims.y:F2}x{dims.z:F2}m) | Đặt: {placementController.PlacedCount}";
        }

        private string BuildValidityStatusLine(out Color statusColor)
        {
            if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.ARRuler)
            {
                statusColor = new Color(0.55f, 0.88f, 1.0f, 1f);
                return "Mẹo: Dùng thước cuộn thực tế đối chiếu với mốc Groundtruth để tính sai số";
            }

            if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.RoomSetup)
            {
                statusColor = new Color(0.98f, 0.84f, 0.35f, 1f);
                return modeSwitcher.CurrentRoomStep switch
                {
                    RoomSetupStep.RoomCorners => "Bước 1: Chạm lần lượt các góc sàn thực tế rồi bấm 'Đóng phòng'",
                    RoomSetupStep.ForbiddenZone => "Bước 2: Chạm 2 góc chéo quanh đồ thật (giường, bàn, tủ) để khóa vùng cấm",
                    _ => "Bước 3: Chạm 2 điểm từ cửa vào để giữ làn đi rộng 0.9m"
                };
            }

            if (placementController == null)
            {
                statusColor = Color.white;
                return "";
            }

            var ev = placementController.LastEvaluation;
            if (!placementController.HasPreviewTarget && !placementController.HasSelectedPlacedItem)
            {
                statusColor = new Color(0.98f, 0.84f, 0.35f, 1f);
                return "Đang quét sàn... (Xanh lá = sàn trống, Cam = đồ thật tự nhận diện)";
            }

            if (modeSwitcher != null && modeSwitcher.CurrentMode == ExperimentMode.BaselineA)
            {
                statusColor = new Color(0.85f, 0.90f, 0.95f, 1f);
                return "Chế độ A (Tự do): Không khóa va chạm - dùng làm mốc so sánh";
            }

            if (!ev.IsValid)
            {
                statusColor = new Color(1.0f, 0.42f, 0.38f, 1f);
                if (ev.HasRealObstacleCollision) return "VA CHẠM ĐỒ VẬT THỰC TẾ / VÙNG CẤM (Đã khóa đặt)";
                if (ev.HasVirtualCollision) return "VA CHẠM ĐỒ NỘI THẤT ẢO KHÁC (Đã khóa đặt)";
                if (ev.IsOutOfBounds) return "VƯỢT RA NGOÀI BIÊN SÀN PHÒNG (Đã khóa đặt)";
                return "KHÔNG PHÙ HỢP BỀ MẶT ĐỠ (Chỉ đặt trên sàn)";
            }

            if (ev.WasWallSnapped)
            {
                statusColor = new Color(0.40f, 0.88f, 1.0f, 1f);
                return "HỢP LỆ - Đã tự hút sát tường và xoay song song tường";
            }

            if (ev.WasAutoSnapped)
            {
                statusColor = new Color(0.40f, 0.88f, 1.0f, 1f);
                return "HỢP LỆ - Đã tự trượt né vật cản sang vị trí gần nhất";
            }

            statusColor = new Color(0.36f, 0.92f, 0.56f, 1f);
            return placementController.HasSelectedPlacedItem
                ? "HỢP LỆ - Kéo để di chuyển, chỉnh cỡ hoặc bấm 'Xong'"
                : "HỢP LỆ - Bấm 'Đặt đồ' để cố định lên sàn";
        }

        private void InitOrUpdateStyles()
        {
            int btnFontSize = Mathf.Clamp(Mathf.RoundToInt(Screen.width / 42f), 15, 26);
            int infoFontSize = Mathf.Clamp(Mathf.RoundToInt(Screen.width / 45f), 14, 24);
            if (m_CardStyle != null && m_LastFontSize == btnFontSize) return;
            m_LastFontSize = btnFontSize;

            Texture2D cardBg = MakeTex(new Color(0.06f, 0.09f, 0.13f, 0.86f));
            Texture2D dockBg = MakeTex(new Color(0.05f, 0.08f, 0.11f, 0.82f));
            Texture2D drawerBg = MakeTex(new Color(0.07f, 0.10f, 0.15f, 0.95f));
            Texture2D warnBg = MakeTex(new Color(0.62f, 0.37f, 0.04f, 0.92f));

            Texture2D btnNormalBg = MakeTex(new Color(0.16f, 0.21f, 0.28f, 0.95f));
            Texture2D btnDisabledBg = MakeTex(new Color(0.11f, 0.14f, 0.19f, 0.72f));
            Texture2D btnHoverBg = MakeTex(new Color(0.22f, 0.29f, 0.38f, 0.98f));
            Texture2D btnActiveBg = MakeTex(new Color(0.09f, 0.50f, 0.35f, 0.98f));
            Texture2D btnPrimaryBg = MakeTex(new Color(0.11f, 0.58f, 0.33f, 0.98f));
            Texture2D btnDangerBg = MakeTex(new Color(0.68f, 0.17f, 0.15f, 0.96f));
            Texture2D btnRecBg = MakeTex(new Color(0.76f, 0.34f, 0.09f, 0.98f));
            Texture2D btnCatBg = MakeTex(new Color(0.14f, 0.19f, 0.26f, 0.96f));
            Texture2D btnCatSelBg = MakeTex(new Color(0.10f, 0.52f, 0.36f, 0.98f));

            m_CardStyle = new GUIStyle(GUI.skin.box);
            m_CardStyle.normal.background = cardBg;

            m_DockStyle = new GUIStyle(GUI.skin.box);
            m_DockStyle.normal.background = dockBg;

            m_DrawerStyle = new GUIStyle(GUI.skin.box);
            m_DrawerStyle.normal.background = drawerBg;

            m_WarnBoxStyle = new GUIStyle(GUI.skin.box)
            {
                font = m_BoldFont,
                fontSize = infoFontSize,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true
            };
            m_WarnBoxStyle.normal.background = warnBg;
            m_WarnBoxStyle.normal.textColor = new Color(1f, 0.96f, 0.80f, 1f);

            m_HeaderStyle = new GUIStyle(GUI.skin.label)
            {
                font = m_BoldFont,
                fontSize = infoFontSize,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true
            };
            m_HeaderStyle.normal.textColor = new Color(0.86f, 0.92f, 0.98f, 1f);

            m_MetaStyle = new GUIStyle(GUI.skin.label)
            {
                font = m_RegularFont,
                fontSize = infoFontSize,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true
            };
            m_MetaStyle.normal.textColor = Color.white;

            m_StatusStyle = new GUIStyle(GUI.skin.label)
            {
                font = m_BoldFont,
                fontSize = infoFontSize,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true
            };
            m_StatusStyle.normal.textColor = new Color(0.36f, 0.92f, 0.56f, 1f);

            m_DrawerTitleStyle = new GUIStyle(GUI.skin.label)
            {
                font = m_BoldFont,
                fontSize = btnFontSize,
                alignment = TextAnchor.MiddleLeft
            };
            m_DrawerTitleStyle.normal.textColor = Color.white;

            m_BtnNormal = CreateButtonStyle(btnNormalBg, btnHoverBg, Color.white, btnFontSize);
            m_BtnDisabled = CreateButtonStyle(btnDisabledBg, btnDisabledBg, new Color(0.55f, 0.60f, 0.68f, 0.85f), btnFontSize);
            m_BtnActive = CreateButtonStyle(btnActiveBg, btnActiveBg, Color.white, btnFontSize);
            m_BtnPrimary = CreateButtonStyle(btnPrimaryBg, btnPrimaryBg, Color.white, btnFontSize);
            m_BtnDanger = CreateButtonStyle(btnDangerBg, btnDangerBg, Color.white, btnFontSize);
            m_BtnRecording = CreateButtonStyle(btnRecBg, btnRecBg, Color.white, btnFontSize);

            m_BtnCatalogItem = CreateButtonStyle(btnCatBg, btnHoverBg, Color.white, btnFontSize);
            m_BtnCatalogItem.wordWrap = true;

            m_BtnCatalogItemSelected = CreateButtonStyle(btnCatSelBg, btnCatSelBg, Color.white, btnFontSize);
            m_BtnCatalogItemSelected.wordWrap = true;
        }

        private GUIStyle CreateButtonStyle(Texture2D normalBg, Texture2D activeBg, Color textCol, int fontSize)
        {
            GUIStyle st = new GUIStyle(GUI.skin.button)
            {
                font = m_BoldFont,
                fontSize = Mathf.Max(14, fontSize),
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(4, 4, 4, 4)
            };
            st.normal.background = normalBg;
            st.normal.textColor = textCol;
            st.hover.background = activeBg;
            st.hover.textColor = textCol;
            st.active.background = activeBg;
            st.active.textColor = textCol;
            return st;
        }

        private Texture2D MakeTex(Color col)
        {
            Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, col);
            tex.Apply();
            m_CreatedTextures.Add(tex);
            return tex;
        }
    }
}
