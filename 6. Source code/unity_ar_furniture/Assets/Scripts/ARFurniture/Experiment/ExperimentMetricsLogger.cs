using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace ARFurniture.Experiment
{
    /// <summary>
    /// Ke thua co che do FPS muot tu FpsText.cs (DepthLab) va mo rong ghi log CSV
    /// phuc vu danh gia dinh luong 8 do do o Chuong 4 (FPS, SolverMs, CollisionRate, TaskTime, AR Ruler).
    /// </summary>
    public class ExperimentMetricsLogger : MonoBehaviour
    {
        [Header("Cau hinh phien do")]
        public string roomId = "living_room_std";
        public string csvFileName = "ar_experiment_metrics.csv";

        private float m_SmoothedDeltaTime = 0.033f;
        private int m_FrameCount;
        private float m_FpsSum;
        private float m_MinFps = float.MaxValue;

        private float m_SolverTimeSumMs;
        private int m_SolverCalls;

        private int m_TotalConfirmedPlacements;
        private int m_CollisionPlacements;
        private int m_OutOfBoundsPlacements;
        private int m_BlockedAttempts;
        private int m_AutoSnapCount;

        private bool m_TrialRunning;
        private float m_TrialStartTime;
        private int m_TrialCounter;

        public float CurrentFps => m_SmoothedDeltaTime > 1e-5f ? 1f / m_SmoothedDeltaTime : 0f;
        public float AverageFps => m_FrameCount > 0 ? m_FpsSum / m_FrameCount : CurrentFps;
        public float AverageSolverMs => m_SolverCalls > 0 ? m_SolverTimeSumMs / m_SolverCalls : 0f;
        public float CollisionRatePercent => m_TotalConfirmedPlacements > 0
            ? 100f * (m_CollisionPlacements + m_OutOfBoundsPlacements) / m_TotalConfirmedPlacements
            : 0f;
        public bool IsTrialRunning => m_TrialRunning;
        public float ElapsedTrialSeconds => m_TrialRunning ? (Time.realtimeSinceStartup - m_TrialStartTime) : 0f;

        private string CsvPath => Path.Combine(Application.persistentDataPath, csvFileName);

        private void Awake()
        {
            EnsureCsvHeader();
        }

        private void Update()
        {
            // Cong thuc lam muot deltaTime ke thua tu FpsText.cs (DepthLab)
            m_SmoothedDeltaTime += (Time.unscaledDeltaTime - m_SmoothedDeltaTime) * 0.1f;

            if (m_TrialRunning && Time.unscaledDeltaTime > 1e-5f)
            {
                float instFps = 1f / Time.unscaledDeltaTime;
                m_FrameCount++;
                m_FpsSum += instFps;
                if (instFps < m_MinFps) m_MinFps = instFps;
            }
        }

        public void StartTrial()
        {
            m_TrialCounter++;
            m_TrialRunning = true;
            m_TrialStartTime = Time.realtimeSinceStartup;
            m_FrameCount = 0;
            m_FpsSum = 0f;
            m_MinFps = float.MaxValue;
            m_SolverTimeSumMs = 0f;
            m_SolverCalls = 0;
            m_TotalConfirmedPlacements = 0;
            m_CollisionPlacements = 0;
            m_OutOfBoundsPlacements = 0;
            m_BlockedAttempts = 0;
            m_AutoSnapCount = 0;
        }

        public void RecordSolverStep(float solveMs)
        {
            m_SolverTimeSumMs += solveMs;
            m_SolverCalls++;
        }

        public void RecordConfirmedPlacement(bool hasCollision, bool isOutOfBounds, bool wasAutoSnapped)
        {
            m_TotalConfirmedPlacements++;
            if (hasCollision) m_CollisionPlacements++;
            if (isOutOfBounds) m_OutOfBoundsPlacements++;
            if (wasAutoSnapped) m_AutoSnapCount++;
        }

        public void RecordBlockedAttempt()
        {
            m_BlockedAttempts++;
        }

        public void EndTrialAndSave(ExperimentMode mode)
        {
            if (!m_TrialRunning) return;

            float taskSec = Time.realtimeSinceStartup - m_TrialStartTime;
            m_TrialRunning = false;

            float minFpsOut = m_FrameCount > 0 ? m_MinFps : CurrentFps;
            string line = string.Format(
                CultureInfo.InvariantCulture,
                "{0},{1},{2},{3},{4:F2},{5:F2},{6:F3},{7},{8},{9},{10},{11:F2},{12:F2}",
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                roomId,
                m_TrialCounter,
                mode,
                AverageFps,
                minFpsOut,
                AverageSolverMs,
                m_TotalConfirmedPlacements,
                m_CollisionPlacements,
                m_OutOfBoundsPlacements,
                m_AutoSnapCount,
                CollisionRatePercent,
                taskSec);

            File.AppendAllText(CsvPath, line + Environment.NewLine);
            Debug.Log($"[MetricsLogger] Da luu ket qua thu nghiem vao: {CsvPath}\n{line}");
        }

        public void LogRulerMeasurement(float measuredMeters, float groundtruthMeters, bool usedDepthApi)
        {
            string path = Path.Combine(Application.persistentDataPath, "ar_ruler_measurements.csv");
            if (!File.Exists(path))
                File.WriteAllText(path, "timestamp,room_id,measured_m,groundtruth_m,abs_error_cm,rel_error_pct,source\n");

            float absErrCm = groundtruthMeters > 0f ? Mathf.Abs(measuredMeters - groundtruthMeters) * 100f : 0f;
            float relErrPct = groundtruthMeters > 0f ? 100f * Mathf.Abs(measuredMeters - groundtruthMeters) / groundtruthMeters : 0f;
            string src = usedDepthApi ? "DepthAPI" : "PlaneRaycastFallback";

            string row = string.Format(
                CultureInfo.InvariantCulture,
                "{0},{1},{2:F4},{3:F4},{4:F2},{5:F2},{6}",
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                roomId,
                measuredMeters,
                groundtruthMeters,
                absErrCm,
                relErrPct,
                src);

            File.AppendAllText(path, row + Environment.NewLine);
        }

        private void EnsureCsvHeader()
        {
            if (File.Exists(CsvPath)) return;
            string header = "timestamp,room_id,trial_id,mode,avg_fps,min_fps,avg_solver_ms," +
                            "confirmed_items,collision_items,out_of_bounds_items,auto_snaps,collision_rate_pct,task_time_s\n";
            File.WriteAllText(CsvPath, header);
        }
    }
}

