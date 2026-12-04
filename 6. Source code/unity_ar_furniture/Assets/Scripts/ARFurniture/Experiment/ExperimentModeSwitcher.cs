using System;
using UnityEngine;

namespace ARFurniture.Experiment
{
    /// <summary>
    /// 3 cau hinh thuc nghiem doi dau (Chuong 1 & Chuong 3):
    /// - BaselineA: Dat tu do theo Raycast, khong kiem tra rang buoc.
    /// - ProposedB: Kiem tra va cham OBB-SAT & bien san (bao do / khoa dat).
    /// - ProposedC: Kiem tra rang buoc + tu dong goi y hut dinh vi tri hop le gan nhat.
    /// </summary>
    public enum ExperimentMode
    {
        BaselineA = 0,
        ProposedB = 1,
        ProposedC = 2
    }

    public enum InteractionTool
    {
        FurniturePlacement = 0,
        ARRuler = 1
    }

    /// <summary>
    /// Quan ly chuyen doi giua 3 cau hinh A/B/C va che do thuoc do AR Ruler ngay trong luc chay app.
    /// </summary>
    public class ExperimentModeSwitcher : MonoBehaviour
    {
        [SerializeField] private ExperimentMode currentMode = ExperimentMode.ProposedC;
        [SerializeField] private InteractionTool currentTool = InteractionTool.FurniturePlacement;

        public ExperimentMode CurrentMode => currentMode;
        public InteractionTool CurrentTool => currentTool;

        public event Action<ExperimentMode> OnModeChanged;
        public event Action<InteractionTool> OnToolChanged;

        public void SetMode(ExperimentMode mode)
        {
            if (currentMode == mode) return;
            currentMode = mode;
            OnModeChanged?.Invoke(currentMode);
        }

        public void SetModeIndex(int index)
        {
            int clamped = Mathf.Clamp(index, 0, 2);
            SetMode((ExperimentMode)clamped);
        }

        public void CycleMode()
        {
            int next = ((int)currentMode + 1) % 3;
            SetMode((ExperimentMode)next);
        }

        public void SetTool(InteractionTool tool)
        {
            if (currentTool == tool) return;
            currentTool = tool;
            OnToolChanged?.Invoke(currentTool);
        }

        public void ToggleRulerTool()
        {
            SetTool(currentTool == InteractionTool.ARRuler
                ? InteractionTool.FurniturePlacement
                : InteractionTool.ARRuler);
        }

        public string GetModeDisplayName()
        {
            return currentMode switch
            {
                ExperimentMode.BaselineA => "Baseline A (Naive)",
                ExperimentMode.ProposedB => "Proposed B (Checked)",
                _ => "Proposed C (Suggested)"
            };
        }
    }
}

