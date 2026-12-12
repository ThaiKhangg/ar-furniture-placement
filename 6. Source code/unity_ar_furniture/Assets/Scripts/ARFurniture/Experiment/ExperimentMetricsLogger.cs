using System;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Profiling;

namespace ARFurniture.Experiment
{
    /// <summary>
    /// Ghi nhan thong so hieu nang va do chinh xac thuc nghiem (v2):
    /// - FPS trung binh dung chuan theo frame time: frameCount / totalElapsedSec (khong lay trung binh 1/dt).
    /// - Cua so truot 500 khung hinh: Rolling FPS, FPS 1% low, Frame time TB (ms).
    /// - Thoi gian CPU/GPU qua FrameTimingManager, bo nho qua Profiler.GetTotalAllocatedMemoryLong.
    /// - Tach rieng va cham ao-ao, va cham vat can that / vung cam va vuot bien phong.
    /// - Ho tro luu sai so thuc cua AR Ruler theo moc groundtruth.
    /// </summary>
    public class ExperimentMetricsLogger : MonoBehaviour
    {
        public const int RollingWindowSize = 500;

        [Header("Cau hinh phien do")]
        public string roomId = "real_room_01";
        public string csvFileName = "ar_experiment_metrics.csv";

        private readonly float[] m_FrameTimes = new float[RollingWindowSize];
        private readonly float[] m_SortedScratch = new float[RollingWindowSize];
        private readonly FrameTiming[] m_FrameTimings = new FrameTiming[1];
        private int m_RingIndex;
        private int m_RingCount;
        private float m_RingTimeSum;

        private int m_TrialFrameCount;
        private float m_TrialTimeSumSec;
        private float m_SolverTimeSumMs;
        private float m_SolverMaxMs;
        private int m_SolverCalls;

        private int m_TotalConfirmedPlacements;
        private int m_VirtualCollisions;
        private int m_RealObstacleCollisions;
        private int m_OutOfBoundsPlacements;
        private int m_BlockedAttempts;
        private int m_AutoSnapCount;

        private bool m_TrialRunning;
        private float m_TrialStartTime;
        private float m_TrialActiveSeconds;
        private ExperimentMode m_TrialMode = ExperimentMode.ProposedC;
        private int m_TrialCounter;

        public float RollingFps => (m_RingCount > 0 && m_RingTimeSum > 1e-5f) ? (m_RingCount / m_RingTimeSum) : 0f;
        public float CurrentFps => RollingFps;
        public float AverageFps => (m_TrialFrameCount > 0 && m_TrialTimeSumSec > 1e-5f)
            ? (m_TrialFrameCount / m_TrialTimeSumSec)
            : RollingFps;
        public float AverageFrameTimeMs => (m_RingCount > 0) ? (1000f * m_RingTimeSum / m_RingCount) : 0f;
        public float AverageSolverMs => m_SolverCalls > 0 ? m_SolverTimeSumMs / m_SolverCalls : 0f;
        public float MaxSolverMs => m_SolverMaxMs;
        public float MemoryAllocatedMB => Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f);
        public float LastCpuFrameMs { get; private set; }
        public float LastGpuFrameMs { get; private set; }

        public float CollisionRatePercent => m_TotalConfirmedPlacements > 0
            ? 100f * (m_VirtualCollisions + m_RealObstacleCollisions + m_OutOfBoundsPlacements) / m_TotalConfirmedPlacements
            : 0f;

        public bool IsTrialRunning => m_TrialRunning;
        public ExperimentMode ActiveTrialMode => m_TrialMode;
        public float ElapsedTrialSeconds => m_TrialRunning
            ? (m_TrialActiveSeconds > 0f ? m_TrialActiveSeconds : (Time.realtimeSinceStartup - m_TrialStartTime))
            : 0f;

        private string CsvPath => Path.Combine(Application.persistentDataPath, csvFileName);

        private void Awake()
        {
            EnsureCsvHeader();
        }

        private void Update()
        {
            RecordFrameDelta(Time.unscaledDeltaTime);

            FrameTimingManager.CaptureFrameTimings();
            uint n = FrameTimingManager.GetLatestTimings(1, m_FrameTimings);
            if (n > 0)
            {
                LastCpuFrameMs = (float)m_FrameTimings[0].cpuFrameTime;
                LastGpuFrameMs = (float)m_FrameTimings[0].gpuFrameTime;
            }
            else
            {
                LastCpuFrameMs = Time.unscaledDeltaTime * 1000f;
                LastGpuFrameMs = 0f;
            }
        }

        /// <summary>
        /// Ghi nhan mot khung hinh moi vao cua so truot 500 khung (public de ho tro Unit Test C#).
        /// </summary>
        public void RecordFrameDelta(float dtSeconds)
        {
            if (dtSeconds <= 1e-6f || dtSeconds > 2.0f) return;

            if (m_RingCount == RollingWindowSize)
                m_RingTimeSum -= m_FrameTimes[m_RingIndex];
            else
                m_RingCount++;

            m_FrameTimes[m_RingIndex] = dtSeconds;
            m_RingTimeSum += dtSeconds;
            m_RingIndex = (m_RingIndex + 1) % RollingWindowSize;

            if (m_TrialRunning)
            {
                m_TrialFrameCount++;
                m_TrialTimeSumSec += dtSeconds;
                // Chi cong thoi gian khung hinh hoat dong (chan buoc nhay khi tam an app nen)
                m_TrialActiveSeconds += Mathf.Min(dtSeconds, 0.25f);
            }
        }

        /// <summary>
        /// Tinh FPS 1% low tu phan vi 99% cua thoi gian khung hinh trong cua so truot 500 khung.
        /// </summary>
        public float ComputeFps1PercentLow()
        {
            if (m_RingCount == 0) return 0f;
            Array.Copy(m_FrameTimes, m_SortedScratch, m_RingCount);
            Array.Sort(m_SortedScratch, 0, m_RingCount);

            int idx99 = Mathf.Clamp(Mathf.CeilToInt(m_RingCount * 0.99f) - 1, 0, m_RingCount - 1);
            float dt99 = m_SortedScratch[idx99];
            return dt99 > 1e-6f ? (1f / dt99) : 0f;
        }

        public void StartTrial() => StartTrial(ExperimentMode.ProposedC);

        public void StartTrial(ExperimentMode mode)
        {
            m_TrialCounter++;
            m_TrialRunning = true;
            m_TrialMode = mode;
            m_TrialStartTime = Time.realtimeSinceStartup;
            m_TrialActiveSeconds = 0f;
            m_TrialFrameCount = 0;
            m_TrialTimeSumSec = 0f;
            m_SolverTimeSumMs = 0f;
            m_SolverMaxMs = 0f;
            m_SolverCalls = 0;
            m_TotalConfirmedPlacements = 0;
            m_VirtualCollisions = 0;
            m_RealObstacleCollisions = 0;
            m_OutOfBoundsPlacements = 0;
            m_BlockedAttempts = 0;
            m_AutoSnapCount = 0;
        }

        public void CancelTrial()
        {
            m_TrialRunning = false;
            m_TrialActiveSeconds = 0f;
        }

        public void RecordSolverStep(float solveMs)
        {
            m_SolverTimeSumMs += solveMs;
            if (solveMs > m_SolverMaxMs) m_SolverMaxMs = solveMs;
            m_SolverCalls++;
        }

        public void RecordConfirmedPlacement(bool virtualCollision, bool realObstacleCollision, bool isOutOfBounds, bool wasAutoSnapped)
        {
            m_TotalConfirmedPlacements++;
            if (virtualCollision) m_VirtualCollisions++;
            if (realObstacleCollision) m_RealObstacleCollisions++;
            if (isOutOfBounds) m_OutOfBoundsPlacements++;
            if (wasAutoSnapped) m_AutoSnapCount++;
        }

        // Tuong thich nguoc signature cu
        public void RecordConfirmedPlacement(bool hasCollision, bool isOutOfBounds, bool wasAutoSnapped)
        {
            RecordConfirmedPlacement(hasCollision, false, isOutOfBounds, wasAutoSnapped);
        }

        public void RecordBlockedAttempt()
        {
            m_BlockedAttempts++;
        }

        public void EndTrialAndSave(ExperimentMode mode)
        {
            if (!m_TrialRunning) return;

            float taskSec = m_TrialActiveSeconds > 0f
                ? m_TrialActiveSeconds
                : (Time.realtimeSinceStartup - m_TrialStartTime);
            m_TrialRunning = false;
            ExperimentMode loggedMode = m_TrialMode;
            if (loggedMode != mode)
                Debug.LogWarning($"[MetricsLogger] Che do ket thuc ({mode}) khac luc bat dau ({loggedMode}); luu theo che do bat dau {loggedMode}.");

            float fps1Low = ComputeFps1PercentLow();
            string line = string.Format(
                CultureInfo.InvariantCulture,
                "{0},{1},{2},{3},{4:F2},{5:F2},{6:F2},{7:F3},{8:F3},{9:F2},{10:F2},{11:F1},{12},{13},{14},{15},{16},{17},{18:F2},{19:F2}",
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                roomId,
                m_TrialCounter,
                loggedMode,
                AverageFps,
                fps1Low,
                AverageFrameTimeMs,
                AverageSolverMs,
                m_SolverMaxMs,
                LastCpuFrameMs,
                LastGpuFrameMs,
                MemoryAllocatedMB,
                m_TotalConfirmedPlacements,
                m_VirtualCollisions,
                m_RealObstacleCollisions,
                m_OutOfBoundsPlacements,
                m_BlockedAttempts,
                m_AutoSnapCount,
                CollisionRatePercent,
                taskSec);

            File.AppendAllText(CsvPath, line + Environment.NewLine);
            Debug.Log($"[MetricsLogger] Da luu ket qua thu nghiem vao: {CsvPath}\n{line}");
        }

        public void LogRulerMeasurement(float measuredMeters, float groundtruthMeters, bool usedDepthApi)
        {
            LogRulerMeasurement(measuredMeters, groundtruthMeters, usedDepthApi ? "DepthAPI" : "PlaneRaycastFallback");
        }

        public void LogRulerMeasurement(float measuredMeters, float groundtruthMeters, string sourceLabel)
        {
            string path = Path.Combine(Application.persistentDataPath, "ar_ruler_measurements.csv");
            if (!File.Exists(path))
                File.WriteAllText(path, "timestamp,room_id,measured_m,groundtruth_m,abs_error_cm,rel_error_pct,within_2cm,source\n");

            float absErrCm = groundtruthMeters > 0f ? Mathf.Abs(measuredMeters - groundtruthMeters) * 100f : 0f;
            float relErrPct = groundtruthMeters > 0f ? 100f * Mathf.Abs(measuredMeters - groundtruthMeters) / groundtruthMeters : 0f;
            int within2cm = (groundtruthMeters > 0f && absErrCm <= 2.0f) ? 1 : 0;
            string src = string.IsNullOrEmpty(sourceLabel) ? "PlaneRaycastFallback" : sourceLabel;

            string row = string.Format(
                CultureInfo.InvariantCulture,
                "{0},{1},{2:F4},{3:F4},{4:F2},{5:F2},{6},{7}",
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                roomId,
                measuredMeters,
                groundtruthMeters,
                absErrCm,
                relErrPct,
                within2cm,
                src);

            File.AppendAllText(path, row + Environment.NewLine);
        }

        private void EnsureCsvHeader()
        {
            if (File.Exists(CsvPath)) return;
            string header = "timestamp,room_id,trial_id,mode,avg_fps,fps_1pct_low,avg_frame_ms,avg_solver_ms,max_solver_ms," +
                            "cpu_ms,gpu_ms,mem_mb,confirmed_items,virtual_collisions,real_collisions,oob_items,blocked_attempts,auto_snaps,collision_rate_pct,task_time_s\n";
            File.WriteAllText(CsvPath, header);
        }
    }
}
