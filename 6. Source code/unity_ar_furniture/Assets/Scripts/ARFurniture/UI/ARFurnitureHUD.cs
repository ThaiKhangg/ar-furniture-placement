using System.Collections.Generic;
using UnityEngine;
using ARFurniture.Experiment;
using ARFurniture.Measurement;
using ARFurniture.Placement;
using ARFurniture.Rendering;
using ARFurniture.Tracking;

namespace ARFurniture.UI
{
    /// <summary>
    /// Giao dien dieu khien di dong (v4 - da nen tang Android ARCore + iOS ARKit):
    /// - Font tieng Viet co dau DejaVuSans + Screen.safeArea (tuong thich tai tho iPhone 14 / Android).
    /// - Bang chon truc tiep 8 mau noi that CC0 (phong khach, phong an, phong ngu).
    /// - Nut Khop khe (Auto-Fit Binary Search), cum Nho - / 1:1 / Lon + (1/3..1:1) va nhan thuoc 3D noi doc OBB.
    /// - Bang kiem chung Tam chieu & Mat phang chieu (Y2) + bang Luu/Tai phuong an bo tri (Y4).
    /// </summary>
    public class ARFurnitureHUD : MonoBehaviour
    {
        [SerializeField] private Camera arCamera;
        [SerializeField] private FurniturePlacementController placementController;
        [SerializeField] private ExperimentModeSwitcher modeSwitcher;
        [SerializeField] private ExperimentMetricsLogger metricsLogger;
        [SerializeField] private ARRulerController arRuler;
        [SerializeField] private RoomModelBuilder roomModel;

        private bool m_FineRotateMode;
        private bool m_ShowCatalogDrawer;
        private bool m_ShowCameraDebugPanel;
        private bool m_ShowLayoutPanel;

        private Font m_RegularFont;
        private Font m_BoldFont;
        private readonly List<Texture2D> m_CreatedTextures = new List<Texture2D>();
        private readonly List<Vector3> m_CatalogDimsScratch = new List<Vector3>();

        private GUIStyle m_CardStyle;
        private GUIStyle m_DockStyle;
        private GUIStyle m_DrawerStyle;
        private GUIStyle m_WarnBoxStyle;
        private GUIStyle m_ToastStyle;
        private GUIStyle m_DimTagStyle;
        private GUIStyle m_HeaderStyle;
        private GUIStyle m_MetaStyle;
        private GUIStyle m_StatusStyle;
        private GUIStyle m_DebugTextStyle;
        private GUIStyle m_DrawerTitleStyle;

        private GUIStyle m_BtnNormal;
        private GUIStyle m_BtnDisabled;
        private GUIStyle m_BtnActive;
        private GUIStyle m_BtnPrimary;
        private GUIStyle m_BtnAccent;
        private GUIStyle m_BtnDanger;
        private GUIStyle m_BtnRecording;
        private GUIStyle m_BtnMini;
        private GUIStyle m_BtnMiniActive;
        private GUIStyle m_BtnCatalogItem;
        private GUIStyle m_BtnCatalogItemSelected;

        private int m_LastFontSize = -1;

        private void Awake()
        {
            if (arCamera == null) arCamera = Camera.main;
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
            float btnH = Mathf.Clamp(h * 0.054f, 52f, 90f);
            float gap = Mathf.Clamp(w * 0.010f, 6f, 12f);

            // === 0. NHAN THUOC KICH THUOC 3D NOI DOC CANH OBB (Y3 - tu tach chong chup) ===
            bool showDimLabels = !m_ShowCatalogDrawer && !m_ShowLayoutPanel && placementController != null
                && (placementController.ShowDimensionGizmo || placementController.ActiveTwoFingerMode == TwoFingerGestureMode.PinchScale);
            if (showDimLabels)
            {
                DrawFloating3DDimensionLabels();
            }

            // === 1. THE TRANG THAI PHIA TREN (DU CHIEU CAO CHO 3 DONG, KHONG CAT CHU) ===
            float topCardH = Mathf.Clamp(h * 0.112f, 114f, 168f);
            Rect topRect = new Rect(usableX, safeTop + 6f, usableW, topCardH);
            GUI.Box(topRect, GUIContent.none, m_CardStyle);
            DrawTopStatusContent(topRect);

            // Hang nut phu nho gon (chi hien nut phu hop voi cong cu hien tai de man hinh gon sach)
            float miniH = Mathf.Clamp(btnH * 0.58f, 34f, 50f);
            float miniY = topRect.yMax + 5f;
            bool inPlacementTool = modeSwitcher == null || modeSwitcher.CurrentTool == InteractionTool.FurniturePlacement;
            bool planesOn = placementController == null || placementController.ShowPlaneVisuals;

            if (inPlacementTool)
            {
                float m5 = (usableW - 4f * gap) / 5f;
                if (HudButton(new Rect(usableX, miniY, m5, miniH), "Tâm chiếu", m_ShowCameraDebugPanel ? m_BtnMiniActive : m_BtnMini))
                {
                    m_ShowCameraDebugPanel = !m_ShowCameraDebugPanel;
                }
                if (HudButton(new Rect(usableX + (m5 + gap), miniY, m5, miniH), "Bố cục", m_ShowLayoutPanel ? m_BtnMiniActive : m_BtnMini))
                {
                    m_ShowLayoutPanel = !m_ShowLayoutPanel;
                    if (m_ShowLayoutPanel) m_ShowCatalogDrawer = false;
                }
                if (HudButton(new Rect(usableX + 2f * (m5 + gap), miniY, m5, miniH), planesOn ? "Lưới: Bật" : "Lưới: Ẩn", planesOn ? m_BtnMiniActive : m_BtnMini))
                {
                    placementController?.TogglePlaneVisuals();
                }
                bool gizmoOn = placementController != null && placementController.ShowDimensionGizmo;
                if (HudButton(new Rect(usableX + 3f * (m5 + gap), miniY, m5, miniH), gizmoOn ? "Cỡ 3D: Bật" : "Cỡ 3D: Tắt", gizmoOn ? m_BtnMiniActive : m_BtnMini))
                {
                    placementController?.ToggleDimensionGizmo();
                }
                if (HudButton(new Rect(usableX + 4f * (m5 + gap), miniY, m5, miniH), m_FineRotateMode ? "Xoay: 1°" : "Xoay: 15°", m_FineRotateMode ? m_BtnMiniActive : m_BtnMini))
                {
                    m_FineRotateMode = !m_FineRotateMode;
                }
            }
            else
            {
                float m2 = (usableW - gap) / 2f;
                if (HudButton(new Rect(usableX, miniY, m2, miniH), "Tâm chiếu", m_ShowCameraDebugPanel ? m_BtnMiniActive : m_BtnMini))
                {
                    m_ShowCameraDebugPanel = !m_ShowCameraDebugPanel;
                }
                if (HudButton(new Rect(usableX + m2 + gap, miniY, m2, miniH), planesOn ? "Lưới sàn: Bật" : "Lưới sàn: Ẩn", planesOn ? m_BtnMiniActive : m_BtnMini))
                {
                    placementController?.TogglePlaneVisuals();
                }
            }

            float topBlockedBottom = miniY + miniH + 6f;

            // Bang kiem chung Tam chieu & Mat phang chieu (Y2 - tra loi truc tiep cau hoi Thay Ngoc)
            if (m_ShowCameraDebugPanel)
            {
                float dbgH = DrawCameraGeometryDebugPanel(usableX, topBlockedBottom, usableW);
                topBlockedBottom += dbgH + 6f;
            }

            // Banner huong dan quet ARSession (neu co canh bao)
            string guide = FurniturePlacementController.GetTrackingGuidanceText();
            if (!string.IsNullOrEmpty(guide))
            {
                float warnH = Mathf.Clamp(btnH * 0.72f, 40f, 62f);
                Rect warnRect = new Rect(usableX, topBlockedBottom, usableW, warnH);
                GUI.Box(warnRect, guide, m_WarnBoxStyle);
                topBlockedBottom = warnRect.yMax + 6f;
            }

            // Thong bao ngan (Khop khe / Luu bo cuc)
            string toast = placementController != null ? placementController.TransientStatusMessage : "";
            if (!string.IsNullOrEmpty(toast))
            {
                float toastH = Mathf.Clamp(btnH * 0.68f, 38f, 58f);
                Rect toastRect = new Rect(usableX, topBlockedBottom, usableW, toastH);
                GUI.Box(toastRect, toast, m_ToastStyle);
                topBlockedBottom = toastRect.yMax + 6f;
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

            bool showRulerFitPanel = modeSwitcher != null
                && modeSwitcher.CurrentTool == InteractionTool.ARRuler
                && arRuler != null
                && arRuler.HasMeasurement
                && placementController != null;

            float rulerPanelH = 0f;
            if (showRulerFitPanel)
            {
                rulerPanelH = DrawRulerFitRecommendationPanel(usableX, usableW, dockTopY - gap, btnH, gap);
            }

            if (placementController != null)
            {
                placementController.HudTopBlockedHeightPx = topBlockedBottom + 6f;
                placementController.HudBottomBlockedHeightPx = (h - dockTopY) + (rulerPanelH > 0f ? rulerPanelH + gap : 0f) + 8f;
                placementController.BlockWorldInput = m_ShowCatalogDrawer || m_ShowLayoutPanel;
            }

            DrawTopModeRow(usableX, usableW, row1Y, btnH, gap);

            if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.ARRuler)
            {
                m_ShowCatalogDrawer = false;
                m_ShowLayoutPanel = false;
                DrawRulerButtons(usableX, usableW, row2Y, row3Y, btnH, gap);
            }
            else if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.RoomSetup)
            {
                m_ShowCatalogDrawer = false;
                m_ShowLayoutPanel = false;
                DrawRoomSetupButtons(usableX, usableW, row2Y, row3Y, btnH, gap);
            }
            else
            {
                DrawPlacementButtons(usableX, usableW, row2Y, row3Y, btnH, gap);
            }

            // === 3. BANG CHON DANH MUC TRUC TIEP (8 MAU) HOAC BANG LUU/TAI BO CUC ===
            if (m_ShowCatalogDrawer && placementController != null)
            {
                DrawCatalogDrawer(usableX, usableW, dockTopY - gap, btnH, gap);
            }
            else if (m_ShowLayoutPanel && placementController != null)
            {
                DrawLayoutPanel(usableX, usableW, dockTopY - gap, btnH, gap);
            }
        }

        private void DrawFloating3DDimensionLabels()
        {
            DimensionGizmoRenderer gizmo = placementController.DimensionGizmo;
            if (gizmo == null || !gizmo.IsVisible || arCamera == null) return;

            var placedRects = new List<Rect>(3);
            DrawWorldTag(gizmo.WidthLabelWorldPos, $"Rộng {gizmo.WidthMeters:F2}m", new Color(0.32f, 0.90f, 1.0f, 1f), placedRects);
            DrawWorldTag(gizmo.DepthLabelWorldPos, $"Sâu {gizmo.DepthMeters:F2}m", new Color(1.0f, 0.80f, 0.30f, 1f), placedRects);
            DrawWorldTag(gizmo.HeightLabelWorldPos, $"Cao {gizmo.HeightMeters:F2}m", new Color(0.54f, 0.98f, 0.50f, 1f), placedRects);
        }

        private void DrawWorldTag(Vector3 worldPos, string text, Color textColor, List<Rect> placedRects)
        {
            Vector3 sp = arCamera.WorldToScreenPoint(worldPos);
            if (sp.z <= 0.15f) return;

            float guiX = sp.x;
            float guiY = Screen.height - sp.y;
            float tagW = Mathf.Clamp(Screen.width * 0.19f, 112f, 174f);
            float tagH = Mathf.Clamp(Screen.height * 0.024f, 26f, 38f);
            if (guiX < tagW * 0.5f + 8f || guiX > Screen.width - tagW * 0.5f - 8f || guiY < Screen.height * 0.17f || guiY > Screen.height * 0.72f)
                return;

            Rect r = new Rect(guiX - tagW * 0.5f, guiY - tagH * 0.5f, tagW, tagH);
            // Tu dong tach doc neu 2 nhan bi de len nhau tren man hinh
            for (int tries = 0; tries < 4; tries++)
            {
                bool overlaps = false;
                for (int i = 0; i < placedRects.Count; i++)
                {
                    if (r.Overlaps(placedRects[i]))
                    {
                        r.y = placedRects[i].yMax + 4f;
                        overlaps = true;
                        break;
                    }
                }
                if (!overlaps) break;
            }
            if (r.yMax > Screen.height * 0.74f) return;

            placedRects.Add(r);
            m_DimTagStyle.normal.textColor = textColor;
            GUI.Box(r, text, m_DimTagStyle);
        }

        private bool HudButton(Rect rect, string label, GUIStyle style)
        {
            if (GUI.Button(rect, label, style))
            {
                placementController?.NotifyHudButtonClicked();
                return true;
            }
            return false;
        }

        private void SwitchPlacementModeSafe(ExperimentMode targetMode)
        {
            bool changedMode = modeSwitcher != null && modeSwitcher.CurrentMode != targetMode;
            if (changedMode && metricsLogger != null && metricsLogger.IsTrialRunning)
            {
                metricsLogger.CancelTrial();
                placementController?.ShowStatusNotice("Đã hủy phiên đo cũ do đổi chế độ - bấm 'Bắt đầu đo' để đo chế độ mới", 3.5f);
            }
            modeSwitcher?.SetTool(InteractionTool.FurniturePlacement);
            modeSwitcher?.SetMode(targetMode);
        }

        private float DrawCameraGeometryDebugPanel(float x, float y, float w)
        {
            float panelH = Mathf.Clamp(Screen.height * 0.135f, 128f, 195f);
            Rect r = new Rect(x, y, w, panelH);
            GUI.Box(r, GUIContent.none, m_DrawerStyle);

            ARCameraGeometryInfo geo = placementController != null ? placementController.CameraGeometry : null;
            string intrLine;
            if (geo != null && geo.HasIntrinsics)
            {
                intrLine = $"Ma trận K: fx={geo.FocalLengthPx.x:F0}, fy={geo.FocalLengthPx.y:F0} | cx={geo.PrincipalPointPx.x:F0}, cy={geo.PrincipalPointPx.y:F0} ({geo.SensorResolution.x}x{geo.SensorResolution.y})";
            }
            else
            {
                intrLine = "Ma trận K: Đang dùng thông số mô phỏng / chờ ARCameraManager";
            }

            string projLine = geo != null
                ? $"Mặt phẳng chiếu P_t: FOV={geo.VerticalFovDeg:F1}°x{geo.HorizontalFovDeg:F1}° | Lệch tâm NDC=({geo.OffAxisShiftNdc.x:F3}, {geo.OffAxisShiftNdc.y:F3}) | Sync={(geo.HasNativeProjection ? "AR" : "Sim")}"
                : "Mặt phẳng chiếu P_t: --";

            string poseLine = geo != null
                ? $"Tâm chiếu O_c: ({geo.OpticalCenterWorld.x:F2}, {geo.OpticalCenterWorld.y:F2}, {geo.OpticalCenterWorld.z:F2})m | Góc=({geo.CameraEulerDeg.x:F0}°,{geo.CameraEulerDeg.y:F0}°,{geo.CameraEulerDeg.z:F0}°)"
                : "Tâm chiếu O_c: --";

            float dist = placementController != null ? placementController.ActiveItemDistanceMeters : 0f;
            float widthM = placementController != null ? placementController.ActiveScaledDimensions.x : 0f;
            float fxScreen = (arCamera != null && Mathf.Abs(arCamera.projectionMatrix.m00) > 1e-4f)
                ? arCamera.projectionMatrix.m00 * Screen.width * 0.5f
                : 800f;
            float projPx = ARCameraGeometryInfo.EstimateProjectedPixelWidth(fxScreen, widthM, dist);
            string lidarTag = (placementController != null && placementController.IsLiDARAvailable)
                ? $"LiDAR ({placementController.LiDARMeshCount} lưới)"
                : (placementController != null && placementController.IsDepthApiLive ? "Depth API" : "3 lớp dự phòng");
            string scaleLine = $"Phối cảnh: z_c={dist:F2}m | w={widthM:F2}m -> ~{projPx:F0}px | Chiều sâu: {lidarTag}";

            GUI.Label(
                new Rect(r.x + 12f, r.y + 8f, r.width - 24f, r.height - 16f),
                $"{intrLine}\n{projLine}\n{poseLine}\n{scaleLine}",
                m_DebugTextStyle);

            return panelH;
        }

        private void DrawTopStatusContent(Rect topRect)
        {
            string modeTxt = modeSwitcher != null ? modeSwitcher.GetModeDisplayName() : "-";
            float fps = metricsLogger != null ? metricsLogger.RollingFps : 0f;
            float fps1 = metricsLogger != null ? metricsLogger.ComputeFps1PercentLow() : 0f;
            float solveMs = placementController != null ? placementController.LastEvaluation.SolveTimeMs : 0f;
            int realObs = (placementController != null ? placementController.AutoDetectedRealObstacleCount : 0)
                        + (roomModel != null ? roomModel.StaticObstacleCount : 0);
            string sensorTag = (placementController != null && placementController.IsLiDARAvailable)
                ? $"LiDAR:{placementController.LiDARMeshCount}"
                : ((placementController != null && placementController.IsDepthApiLive) ? "Depth" : "PC");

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

            if (HudButton(new Rect(x, y, c5, btnH), "A: Tự do", stA))
                SwitchPlacementModeSafe(ExperimentMode.BaselineA);
            if (HudButton(new Rect(x + (c5 + gap), y, c5, btnH), "B: Chặn", stB))
                SwitchPlacementModeSafe(ExperimentMode.ProposedB);
            if (HudButton(new Rect(x + 2f * (c5 + gap), y, c5, btnH), "C: Tự hút", stC))
                SwitchPlacementModeSafe(ExperimentMode.ProposedC);

            bool isRoom = modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.RoomSetup;
            if (HudButton(new Rect(x + 3f * (c5 + gap), y, c5, btnH), isRoom ? "Thoát S" : "Phòng S", isRoom ? m_BtnActive : m_BtnNormal))
            {
                roomModel?.CancelPendingTap();
                modeSwitcher?.ToggleRoomSetupTool();
            }

            bool isRuler = modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.ARRuler;
            if (HudButton(new Rect(x + 4f * (c5 + gap), y, c5, btnH), isRuler ? "Thoát Đo" : "Thước đo", isRuler ? m_BtnActive : m_BtnNormal))
            {
                roomModel?.CancelPendingTap();
                modeSwitcher?.ToggleRulerTool();
            }
        }

        private void DrawPlacementButtons(float x, float w, float row2Y, float row3Y, float btnH, float gap)
        {
            // Hang 2 (6 nut gon): Nho - / 1:1 / Lon + / Khop khe / -15 / +15
            float c6 = (w - 5f * gap) / 6f;
            float rotStep = m_FineRotateMode ? 1f : 15f;
            bool isScale1To1 = placementController == null || placementController.IsActiveScaleDefault;
            int scalePct = placementController != null ? Mathf.RoundToInt(placementController.ActiveScale * 100f) : 100;
            float minSc = placementController != null ? placementController.MinScale : FurniturePlacementController.DefaultMinScale;
            bool isAtMaxScale = placementController == null || placementController.ActiveScale >= FurniturePlacementController.MaxScale - 0.005f;
            bool isAtMinScale = placementController != null && placementController.ActiveScale <= minSc + 0.005f;

            if (HudButton(new Rect(x, row2Y, c6, btnH), "Nhỏ -", isAtMinScale ? m_BtnDisabled : m_BtnNormal))
                placementController?.AdjustActiveScale(-0.10f);

            string scaleLabel = isScale1To1 ? "1:1" : $"{scalePct}%";
            if (HudButton(new Rect(x + (c6 + gap), row2Y, c6, btnH), scaleLabel, isScale1To1 ? m_BtnActive : m_BtnNormal))
                placementController?.ResetActiveScaleTo1To1();

            if (HudButton(new Rect(x + 2f * (c6 + gap), row2Y, c6, btnH), "Lớn +", isAtMaxScale ? m_BtnDisabled : m_BtnNormal))
                placementController?.AdjustActiveScale(0.10f);

            bool blocked = modeSwitcher != null
                && modeSwitcher.CurrentMode != ExperimentMode.BaselineA
                && placementController != null
                && (placementController.HasPreviewTarget || placementController.HasSelectedPlacedItem)
                && !placementController.LastEvaluation.IsValid;
            if (HudButton(new Rect(x + 3f * (c6 + gap), row2Y, c6, btnH), "Khớp khe", blocked ? m_BtnAccent : m_BtnNormal))
                placementController?.AutoFitActiveItemToSpace();

            if (HudButton(new Rect(x + 4f * (c6 + gap), row2Y, c6, btnH), $"-{rotStep:F0}°", m_BtnNormal))
                placementController?.RotateActiveItem(-rotStep);

            if (HudButton(new Rect(x + 5f * (c6 + gap), row2Y, c6, btnH), $"+{rotStep:F0}°", m_BtnNormal))
                placementController?.RotateActiveItem(rotStep);

            // Hang 3 (4 nut chinh): Danh muc (8), Hoan tac / Xoa chon, Dat do / Xong, Bat dau do / Luu Log
            float c4 = (w - 3f * gap) / 4f;
            bool hasSel = placementController != null && placementController.HasSelectedPlacedItem;

            int catCount = placementController != null ? placementController.CatalogCount : 8;
            string catLabel = m_ShowCatalogDrawer ? "Đóng mục" : $"Danh mục ({catCount})";
            if (HudButton(new Rect(x, row3Y, c4, btnH), catLabel, m_ShowCatalogDrawer ? m_BtnActive : m_BtnNormal))
            {
                m_ShowCatalogDrawer = !m_ShowCatalogDrawer;
                if (m_ShowCatalogDrawer) m_ShowLayoutPanel = false;
            }

            if (hasSel)
            {
                if (HudButton(new Rect(x + (c4 + gap), row3Y, c4, btnH), "Xóa chọn", m_BtnDanger))
                    placementController?.DeleteSelectedPlacedItem();

                if (HudButton(new Rect(x + 2f * (c4 + gap), row3Y, c4, btnH), "Xong", m_BtnPrimary))
                    placementController?.ConfirmCurrentPlacement();

                if (HudButton(new Rect(x + 3f * (c4 + gap), row3Y, c4, btnH), "Bỏ chọn", m_BtnNormal))
                    placementController?.DeselectPlacedItem();
            }
            else
            {
                if (HudButton(new Rect(x + (c4 + gap), row3Y, c4, btnH), "Hoàn tác", m_BtnNormal))
                    placementController?.UndoLastPlaced();

                string placeLabel = blocked ? "Bị chặn" : "Đặt đồ";
                GUIStyle placeStyle = blocked ? m_BtnDanger : m_BtnPrimary;
                if (HudButton(new Rect(x + 2f * (c4 + gap), row3Y, c4, btnH), placeLabel, placeStyle))
                {
                    m_ShowCatalogDrawer = false;
                    m_ShowLayoutPanel = false;
                    placementController?.ConfirmCurrentPlacement();
                }

                bool running = metricsLogger != null && metricsLogger.IsTrialRunning;
                string trialBtn = running ? "Lưu Log" : "Bắt đầu đo";
                if (HudButton(new Rect(x + 3f * (c4 + gap), row3Y, c4, btnH), trialBtn, running ? m_BtnRecording : m_BtnNormal))
                {
                    if (metricsLogger != null && modeSwitcher != null)
                    {
                        if (running)
                            metricsLogger.EndTrialAndSave(modeSwitcher.CurrentMode);
                        else
                        {
                            placementController?.ClearAllPlaced();
                            placementController?.ResetActiveScaleTo1To1();
                            metricsLogger.StartTrial(modeSwitcher.CurrentMode);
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
            float headerH = Mathf.Clamp(btnH * 0.68f, 38f, 58f);
            float itemH = Mathf.Clamp(btnH * 1.05f, 58f, 94f);
            float innerPad = 12f;
            float drawerH = innerPad * 2f + headerH + gap + rows * itemH + (rows - 1) * gap;
            float drawerY = Mathf.Max(Screen.height * 0.16f, bottomY - drawerH);

            Rect panelRect = new Rect(x, drawerY, w, drawerH);
            GUI.Box(panelRect, GUIContent.none, m_DrawerStyle);

            float closeW = Mathf.Clamp(w * 0.22f, 90f, 145f);
            GUI.Label(
                new Rect(panelRect.x + innerPad, panelRect.y + innerPad, panelRect.width - closeW - innerPad * 2f - gap, headerH),
                $"Danh mục nội thất ({count} mẫu - chuẩn 1:1)",
                m_DrawerTitleStyle);

            if (HudButton(new Rect(panelRect.xMax - innerPad - closeW, panelRect.y + innerPad, closeW, headerH), "Đóng", m_BtnNormal))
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

                if (HudButton(cellRect, $"{itemName}\n{footprint}", isSel ? m_BtnCatalogItemSelected : m_BtnCatalogItem))
                {
                    placementController.SelectFurnitureByIndex(i);
                    m_ShowCatalogDrawer = false;
                }
            }
        }

        private void DrawLayoutPanel(float x, float w, float bottomY, float btnH, float gap)
        {
            float headerH = Mathf.Clamp(btnH * 0.68f, 38f, 58f);
            float innerPad = 12f;
            float drawerH = innerPad * 2f + headerH + gap + btnH * 2f + gap;
            float drawerY = Mathf.Max(Screen.height * 0.25f, bottomY - drawerH);

            Rect panelRect = new Rect(x, drawerY, w, drawerH);
            GUI.Box(panelRect, GUIContent.none, m_DrawerStyle);

            float closeW = Mathf.Clamp(w * 0.22f, 90f, 145f);
            GUI.Label(
                new Rect(panelRect.x + innerPad, panelRect.y + innerPad, panelRect.width - closeW - innerPad * 2f - gap, headerH),
                "Lưu / Tải phương án bố trí phòng (JSON)",
                m_DrawerTitleStyle);

            if (HudButton(new Rect(panelRect.xMax - innerPad - closeW, panelRect.y + innerPad, closeW, headerH), "Đóng", m_BtnNormal))
            {
                m_ShowLayoutPanel = false;
                return;
            }

            float r1Y = panelRect.y + innerPad + headerH + gap;
            float r2Y = r1Y + btnH + gap;
            float c2 = (panelRect.width - innerPad * 2f - gap) / 2f;

            if (HudButton(new Rect(panelRect.x + innerPad, r1Y, c2, btnH), "Lưu Phương án 1", m_BtnPrimary))
            {
                placementController.SaveLayoutToSlot(1);
                m_ShowLayoutPanel = false;
            }
            bool has1 = placementController.HasSavedLayoutSlot(1);
            if (HudButton(new Rect(panelRect.x + innerPad + c2 + gap, r1Y, c2, btnH), has1 ? "Tải Phương án 1" : "Phương án 1 (Trống)", has1 ? m_BtnAccent : m_BtnDisabled))
            {
                placementController.LoadLayoutFromSlot(1);
                m_ShowLayoutPanel = false;
            }

            if (HudButton(new Rect(panelRect.x + innerPad, r2Y, c2, btnH), "Lưu Phương án 2", m_BtnPrimary))
            {
                placementController.SaveLayoutToSlot(2);
                m_ShowLayoutPanel = false;
            }
            bool has2 = placementController.HasSavedLayoutSlot(2);
            if (HudButton(new Rect(panelRect.x + innerPad + c2 + gap, r2Y, c2, btnH), has2 ? "Tải Phương án 2" : "Phương án 2 (Trống)", has2 ? m_BtnAccent : m_BtnDisabled))
            {
                placementController.LoadLayoutFromSlot(2);
                m_ShowLayoutPanel = false;
            }
        }

        private void DrawRoomSetupButtons(float x, float w, float row2Y, float row3Y, float btnH, float gap)
        {
            float c3 = (w - 2f * gap) / 3f;
            RoomSetupStep step = modeSwitcher != null ? modeSwitcher.CurrentRoomStep : RoomSetupStep.RoomCorners;

            if (HudButton(new Rect(x, row2Y, c3, btnH), "1. Góc phòng", step == RoomSetupStep.RoomCorners ? m_BtnActive : m_BtnNormal))
            {
                roomModel?.CancelPendingTap();
                modeSwitcher?.SetRoomStep(RoomSetupStep.RoomCorners);
            }
            if (HudButton(new Rect(x + (c3 + gap), row2Y, c3, btnH), "2. Vùng cấm", step == RoomSetupStep.ForbiddenZone ? m_BtnActive : m_BtnNormal))
            {
                roomModel?.CancelPendingTap();
                modeSwitcher?.SetRoomStep(RoomSetupStep.ForbiddenZone);
            }
            if (HudButton(new Rect(x + 2f * (c3 + gap), row2Y, c3, btnH), "3. Làn đi 0.9m", step == RoomSetupStep.WalkwayLane ? m_BtnActive : m_BtnNormal))
            {
                roomModel?.CancelPendingTap();
                modeSwitcher?.SetRoomStep(RoomSetupStep.WalkwayLane);
            }

            if (HudButton(new Rect(x, row3Y, c3, btnH), "Đóng phòng", m_BtnPrimary))
                roomModel?.CloseRoomPolygon();
            if (HudButton(new Rect(x + (c3 + gap), row3Y, c3, btnH), "Xóa phòng S", m_BtnDanger))
                roomModel?.ClearAllRoomData();
            if (HudButton(new Rect(x + 2f * (c3 + gap), row3Y, c3, btnH), "Xong -> Đặt đồ", m_BtnNormal))
            {
                roomModel?.CancelPendingTap();
                modeSwitcher?.SetTool(InteractionTool.FurniturePlacement);
            }
        }

        private float DrawRulerFitRecommendationPanel(float x, float w, float bottomY, float btnH, float gap)
        {
            float spanM = arRuler.HorizontalSpanMeters > 0.05f ? arRuler.HorizontalSpanMeters : arRuler.LastDistanceMeters;
            if (spanM <= 0.05f) return 0f;

            int activeIdx = placementController.SelectedIndex;
            string itemId = placementController.GetCatalogItemId(activeIdx);
            string itemName = placementController.GetCatalogItemDisplayName(activeIdx);
            Vector3 fullDims = placementController.GetCatalogItemFullDimensions(activeIdx);
            float minScale = placementController.MinScale;

            SpanFitAssessment fit = ARRulerController.EvaluateFitForSpan(
                itemId, itemName, fullDims, spanM, minScale, FurniturePlacementController.MaxScale);

            int catCount = placementController.CatalogCount;
            m_CatalogDimsScratch.Clear();
            for (int i = 0; i < catCount; i++)
                m_CatalogDimsScratch.Add(placementController.GetCatalogItemFullDimensions(i));
            List<int> fitFullList = ARRulerController.FindCatalogIndicesFittingAtFullScale(m_CatalogDimsScratch, spanM);

            float innerPad = 10f;
            float summaryH = Mathf.Clamp(btnH * 0.92f, 48f, 76f);
            float applyBtnH = fit.CanFitByScaling ? Mathf.Clamp(btnH * 0.86f, 46f, 72f) : 0f;
            float suggestLabelH = Mathf.Clamp(btnH * 0.44f, 24f, 38f);
            float suggestBtnH = fitFullList.Count > 0 ? Mathf.Clamp(btnH * 0.90f, 48f, 74f) : 0f;

            float panelH = innerPad * 2f + summaryH
                + (applyBtnH > 0f ? gap + applyBtnH : 0f)
                + gap + suggestLabelH
                + (suggestBtnH > 0f ? 4f + suggestBtnH : 0f);
            float panelY = Mathf.Max(Screen.height * 0.22f, bottomY - panelH);

            Rect panelRect = new Rect(x, panelY, w, panelH);
            GUI.Box(panelRect, GUIContent.none, m_DrawerStyle);

            float curY = panelRect.y + innerPad;
            float innerW = panelRect.width - innerPad * 2f;

            string summaryTxt;
            int fitPct = Mathf.RoundToInt(fit.SuggestedScale * 100f);
            if (fit.FitsAtFullScale)
            {
                summaryTxt = $"Đối chiếu khe {spanM:F2}m với {fit.DisplayName} ({fit.ItemFullWidthMeters:F2}m): Vừa nguyên bản 1:1 (dư {fit.MarginOrShortfallCm:F0} cm).";
            }
            else if (fit.CanFitByScaling)
            {
                Vector3 sd = fit.SuggestedDimsMeters;
                summaryTxt = $"Khe {spanM:F2}m vs {fit.DisplayName} ({fit.ItemFullWidthMeters:F2}m): Thiếu {Mathf.Abs(fit.MarginOrShortfallCm):F0} cm ở 1:1 -> Gợi ý thu {fitPct}% ({sd.x:F2}x{sd.y:F2}x{sd.z:F2}m).";
            }
            else
            {
                int minPct = Mathf.RoundToInt(minScale * 100f);
                summaryTxt = $"Khe {spanM:F2}m nhỏ hơn ngưỡng tối thiểu {minPct}% của {fit.DisplayName} ({fit.SuggestedDimsMeters.x:F2}m). Hãy chọn mẫu gọn hơn bên dưới:";
            }
            GUI.Label(new Rect(panelRect.x + innerPad, curY, innerW, summaryH), summaryTxt, m_MetaStyle);
            curY += summaryH;

            if (applyBtnH > 0f)
            {
                curY += gap;
                string applyTxt = fit.FitsAtFullScale
                    ? $"Đặt {fit.DisplayName} (1:1) thẳng hàng khe {spanM:F2}m"
                    : $"Áp dụng {fit.DisplayName} cỡ {fitPct}% ({fit.SuggestedDimsMeters.x:F2}m) & Đặt đồ";
                if (HudButton(new Rect(panelRect.x + innerPad, curY, innerW, applyBtnH), applyTxt, fit.FitsAtFullScale ? m_BtnPrimary : m_BtnAccent))
                {
                    placementController.ApplyMeasuredSpanToItem(activeIdx, fit.SuggestedScale, arRuler.SpanAlignYawDeg, spanM);
                }
                curY += applyBtnH;
            }

            curY += gap;
            string suggestHeader = fitFullList.Count > 0
                ? $"Mẫu vừa nguyên bản 1:1 với khe {spanM:F2}m (chạm để đặt ngay):"
                : $"Không có mẫu nào rộng <= {spanM:F2}m ở tỷ lệ nguyên bản 1:1.";
            GUI.Label(new Rect(panelRect.x + innerPad, curY, innerW, suggestLabelH), suggestHeader, m_DebugTextStyle);
            curY += suggestLabelH;

            if (suggestBtnH > 0f)
            {
                curY += 4f;
                int showCount = Mathf.Min(4, fitFullList.Count);
                float cellW = (innerW - gap * (showCount - 1)) / showCount;
                for (int k = 0; k < showCount; k++)
                {
                    int catIdx = fitFullList[k];
                    string n = placementController.GetCatalogItemDisplayName(catIdx);
                    float cw = m_CatalogDimsScratch[catIdx].x;
                    Rect bRect = new Rect(panelRect.x + innerPad + k * (cellW + gap), curY, cellW, suggestBtnH);
                    if (HudButton(bRect, $"{n}\n{cw:F2}m", m_BtnCatalogItem))
                    {
                        placementController.ApplyMeasuredSpanToItem(catIdx, FurniturePlacementController.MaxScale, arRuler.SpanAlignYawDeg, spanM);
                    }
                }
            }

            return panelH;
        }

        private void DrawRulerButtons(float x, float w, float row2Y, float row3Y, float btnH, float gap)
        {
            float c2 = (w - gap) / 2f;
            float gt = arRuler != null ? arRuler.SelectedGroundtruthMeters : 1.0f;

            if (HudButton(new Rect(x, row2Y, w, btnH), $"Mốc chuẩn Groundtruth: {gt:F2} m (Chạm để đổi)", m_BtnNormal))
                arRuler?.CycleGroundtruthPreset();

            if (HudButton(new Rect(x, row3Y, c2, btnH), "Xóa đoạn đo", m_BtnDanger))
                arRuler?.ClearMeasurement();
            if (HudButton(new Rect(x + c2 + gap, row3Y, c2, btnH), "Quay lại đặt đồ", m_BtnPrimary))
                modeSwitcher?.SetTool(InteractionTool.FurniturePlacement);
        }

        private string BuildItemInfoLine()
        {
            if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.ARRuler)
            {
                if (arRuler != null && arRuler.HasMeasurement)
                {
                    return $"Đo được: {arRuler.LastDistanceMeters * 100f:F1} cm | Chuẩn: {arRuler.SelectedGroundtruthMeters * 100f:F0} cm | Sai số: {arRuler.LastErrorCm:F1} cm [{arRuler.LastSourceLabel}]";
                }
                if (arRuler != null && arRuler.HasPointAOnly)
                {
                    return "Đã chấm Điểm A (chấm xanh) - Hãy chạm Điểm B ở mép còn lại (cách >= 5 cm)";
                }
                return "Thước đo AR: Chạm lần lượt 2 điểm trên sàn hoặc 2 mép khe trống để đo";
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
            string gestureTag = placementController.ActiveTwoFingerMode switch
            {
                TwoFingerGestureMode.PinchScale => " [Thu/Phóng 2 ngón]",
                TwoFingerGestureMode.RotateYaw => " [Xoay 2 ngón]",
                _ => ""
            };
            return $"{item} | {scaleTag} ({dims.x:F2}x{dims.y:F2}x{dims.z:F2}m) | Đặt: {placementController.PlacedCount}{gestureTag}";
        }

        private string BuildValidityStatusLine(out Color statusColor)
        {
            if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.ARRuler)
            {
                statusColor = new Color(0.55f, 0.88f, 1.0f, 1f);
                if (arRuler != null && arRuler.HasMeasurement)
                    return "Đã đo xong - Chọn gợi ý bên dưới để đặt vừa khe";
                if (arRuler != null && arRuler.HasPointAOnly)
                    return "Đã chấm Điểm A (chấm xanh) - Chạm tiếp Điểm B";
                return "Chạm 2 mép khe trống để đo & gợi ý cỡ đồ vừa 1:1";
            }

            if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.RoomSetup)
            {
                statusColor = new Color(0.98f, 0.84f, 0.35f, 1f);
                if (roomModel != null && roomModel.HasPendingSecondTap)
                    return "Đã chấm Điểm 1 (chấm màu) - Chạm tiếp Điểm 2 đối diện";
                return modeSwitcher.CurrentRoomStep switch
                {
                    RoomSetupStep.RoomCorners => "Bước 1: Chạm các góc sàn thực rồi bấm 'Đóng phòng'",
                    RoomSetupStep.ForbiddenZone => "Bước 2: Chạm 2 góc chéo quanh đồ thật để khóa vùng cấm",
                    _ => "Bước 3: Chạm 2 điểm từ cửa vào để giữ làn đi 0.9m"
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
                if (ev.HasRealObstacleCollision) return "VA CHẠM ĐỒ THẬT - Chụm 2 ngón hoặc bấm 'Khớp khe'";
                if (ev.HasVirtualCollision) return "VA CHẠM ĐỒ ẢO - Chụm 2 ngón hoặc bấm 'Khớp khe'";
                if (ev.IsOutOfBounds) return "VƯỢT BIÊN SÀN - Kéo vào trong hoặc bấm 'Khớp khe'";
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
                ? "HỢP LỆ - 1 ngón kéo, 2 ngón chụm cỡ/xoay hoặc bấm 'Xong'"
                : "HỢP LỆ - Bấm 'Đặt đồ' (2 ngón chụm thu nhỏ tới 1/3 hoặc xoay)";
        }

        private void InitOrUpdateStyles()
        {
            int btnFontSize = Mathf.Clamp(Mathf.RoundToInt(Screen.width / 43f), 14, 25);
            int infoFontSize = Mathf.Clamp(Mathf.RoundToInt(Screen.width / 46f), 13, 23);
            if (m_CardStyle != null && m_LastFontSize == btnFontSize) return;
            m_LastFontSize = btnFontSize;

            Texture2D cardBg = MakeTex(new Color(0.06f, 0.09f, 0.13f, 0.86f));
            Texture2D dockBg = MakeTex(new Color(0.05f, 0.08f, 0.11f, 0.84f));
            Texture2D drawerBg = MakeTex(new Color(0.07f, 0.10f, 0.15f, 0.95f));
            Texture2D warnBg = MakeTex(new Color(0.62f, 0.37f, 0.04f, 0.92f));
            Texture2D toastBg = MakeTex(new Color(0.08f, 0.36f, 0.52f, 0.94f));
            Texture2D dimTagBg = MakeTex(new Color(0.05f, 0.08f, 0.12f, 0.82f));

            Texture2D btnNormalBg = MakeTex(new Color(0.16f, 0.21f, 0.28f, 0.95f));
            Texture2D btnDisabledBg = MakeTex(new Color(0.11f, 0.14f, 0.19f, 0.72f));
            Texture2D btnHoverBg = MakeTex(new Color(0.22f, 0.29f, 0.38f, 0.98f));
            Texture2D btnActiveBg = MakeTex(new Color(0.09f, 0.50f, 0.35f, 0.98f));
            Texture2D btnPrimaryBg = MakeTex(new Color(0.11f, 0.58f, 0.33f, 0.98f));
            Texture2D btnAccentBg = MakeTex(new Color(0.08f, 0.48f, 0.68f, 0.98f));
            Texture2D btnDangerBg = MakeTex(new Color(0.68f, 0.17f, 0.15f, 0.96f));
            Texture2D btnRecBg = MakeTex(new Color(0.76f, 0.34f, 0.09f, 0.98f));
            Texture2D btnMiniBg = MakeTex(new Color(0.10f, 0.14f, 0.20f, 0.85f));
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

            m_ToastStyle = new GUIStyle(GUI.skin.box)
            {
                font = m_BoldFont,
                fontSize = infoFontSize,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true
            };
            m_ToastStyle.normal.background = toastBg;
            m_ToastStyle.normal.textColor = Color.white;

            m_DimTagStyle = new GUIStyle(GUI.skin.box)
            {
                font = m_BoldFont,
                fontSize = Mathf.Max(12, infoFontSize - 2),
                alignment = TextAnchor.MiddleCenter
            };
            m_DimTagStyle.normal.background = dimTagBg;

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

            m_DebugTextStyle = new GUIStyle(GUI.skin.label)
            {
                font = m_RegularFont,
                fontSize = Mathf.Max(12, infoFontSize - 2),
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true
            };
            m_DebugTextStyle.normal.textColor = new Color(0.86f, 0.96f, 1.0f, 1f);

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
            m_BtnAccent = CreateButtonStyle(btnAccentBg, btnAccentBg, Color.white, btnFontSize);
            m_BtnDanger = CreateButtonStyle(btnDangerBg, btnDangerBg, Color.white, btnFontSize);
            m_BtnRecording = CreateButtonStyle(btnRecBg, btnRecBg, Color.white, btnFontSize);

            m_BtnMini = CreateButtonStyle(btnMiniBg, btnHoverBg, new Color(0.88f, 0.92f, 0.96f, 1f), Mathf.Max(13, infoFontSize - 1));
            m_BtnMiniActive = CreateButtonStyle(btnAccentBg, btnAccentBg, Color.white, Mathf.Max(13, infoFontSize - 1));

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
                fontSize = Mathf.Max(13, fontSize),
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
