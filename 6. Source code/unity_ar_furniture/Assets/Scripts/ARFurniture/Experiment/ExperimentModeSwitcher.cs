using System;
using UnityEngine;

namespace ARFurniture.Experiment
{
    /// <summary>
    /// 3 cau hinh thuc nghiem doi dau (Chuong 1 & Chuong 3):
    /// - BaselineA: Dat tu do theo Raycast, khong kiem tra rang buoc.
    /// - ProposedB: Kiem tra rang buoc cung Omega (va cham OBB-SAT, bien phong, vung cam, lan di).
    /// - ProposedC: Kiem tra rang buoc cung + toi uu cuc bo / PBD hut vi tri hop le & sat tuong.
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
        ARRuler = 1,
        RoomSetup = 2
    }

    public enum RoomSetupStep
    {
        RoomCorners = 0,
        ForbiddenZone = 1,
        WalkwayLane = 2
    }

    /// <summary>
    /// Quan ly chuyen doi giua 3 cau hinh A/B/C, che do ve phong S va thuoc do AR Ruler.
    /// </summary>
    public class ExperimentModeSwitcher : MonoBehaviour
    {
        [SerializeField] private ExperimentMode currentMode = ExperimentMode.ProposedC;
        [SerializeField] private InteractionTool currentTool = InteractionTool.FurniturePlacement;
        [SerializeField] private RoomSetupStep currentRoomStep = RoomSetupStep.RoomCorners;

        public ExperimentMode CurrentMode => currentMode;
        public InteractionTool CurrentTool => currentTool;
        public RoomSetupStep CurrentRoomStep => currentRoomStep;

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
            SetMode((ExperimentMode)Mathf.Clamp(index, 0, 2));
        }

        public void CycleMode()
        {
            SetMode((ExperimentMode)(((int)currentMode + 1) % 3));
        }

        public void SetTool(InteractionTool tool)
        {
            if (currentTool == tool) return;
            currentTool = tool;
            OnToolChanged?.Invoke(currentTool);
        }

        public void SetRoomStep(RoomSetupStep step)
        {
            currentRoomStep = step;
            SetTool(InteractionTool.RoomSetup);
        }

        public void ToggleRulerTool()
        {
            SetTool(currentTool == InteractionTool.ARRuler
                ? InteractionTool.FurniturePlacement
                : InteractionTool.ARRuler);
        }

        public void ToggleRoomSetupTool()
        {
            SetTool(currentTool == InteractionTool.RoomSetup
                ? InteractionTool.FurniturePlacement
                : InteractionTool.RoomSetup);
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
