using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;


namespace Diagnostics
{
    // Writes one CSV row per second with frame rate, frame times, memory and the active scene,
    // so the game's performance can be measured on a real device. Started automatically,
    // kept across scenes; the file is in Application.persistentDataPath (perf_*.csv).
    public class PerformanceLogger : MonoBehaviour
    {
        private const float Interval = 1.0f;
        private const double Megabyte = 1024.0 * 1024.0;

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private readonly FrameTiming[] _timings = new FrameTiming[1];

        private StreamWriter _writer;
        private float _windowStart, _windowElapsed, _windowMaxFrame;
        private int _windowFrames, _sceneObjects, _gcAtStart;
        private double _cpuSum, _gpuSum;
        private int _timingSamples;
        private string _sceneName = "";


        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (FindAnyObjectByType<PerformanceLogger>() != null) return;

            GameObject logger = new ("Performance Logger");
            DontDestroyOnLoad(logger);
            logger.AddComponent<PerformanceLogger>();
        }

        private void Awake()
        {
            string path = Path.Combine(Application.persistentDataPath,
                "perf_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", Invariant) + ".csv");
            _writer = new StreamWriter(path, false, Encoding.UTF8) { AutoFlush = true };

            _writer.WriteLine("# device," + Clean(SystemInfo.deviceModel));
            _writer.WriteLine("# os," + Clean(SystemInfo.operatingSystem));
            _writer.WriteLine("# cpu," + Clean(SystemInfo.processorType) + " x" + SystemInfo.processorCount
                              + " @" + SystemInfo.processorFrequency + "MHz");
            _writer.WriteLine("# gpu," + Clean(SystemInfo.graphicsDeviceName) + " (" + Clean(SystemInfo.graphicsDeviceVersion) + ")");
            _writer.WriteLine("# ram_mb," + SystemInfo.systemMemorySize);
            _writer.WriteLine("# screen," + Screen.width + "x" + Screen.height + " dpi " + Screen.dpi.ToString("0", Invariant)
                              + " refresh " + Screen.currentResolution.refreshRateRatio.value.ToString("0", Invariant) + "Hz");
            _writer.WriteLine("# target_fps," + Application.targetFrameRate + " vsync " + QualitySettings.vSyncCount
                              + " quality " + QualitySettings.names[QualitySettings.GetQualityLevel()]);
            _writer.WriteLine("time_s,scene,scene_objects,fps,frame_avg_ms,frame_max_ms,cpu_main_ms,gpu_ms,"
                              + "allocated_mb,reserved_mb,mono_used_mb,mono_heap_mb,gc_collections,battery");

            SceneManager.sceneLoaded += OnSceneLoaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
            StartWindow();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            _writer?.Dispose();
        }

        private void Update()
        {
            float frame = Time.unscaledDeltaTime;
            _windowFrames++;
            _windowElapsed += frame;
            if (frame > _windowMaxFrame) _windowMaxFrame = frame;

            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _timings) > 0)
            {
                _cpuSum += _timings[0].cpuMainThreadFrameTime;
                _gpuSum += _timings[0].gpuFrameTime;
                _timingSamples++;
            }

            if (Time.realtimeSinceStartup - _windowStart >= Interval) WriteRow();
        }


        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _sceneName = scene.name;
            // Counted once per scene: every active object, including the ones created by the installers.
            _sceneObjects = FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
        }

        private void WriteRow()
        {
            float fps = _windowFrames / Mathf.Max(_windowElapsed, 0.0001f);
            string cpu = _timingSamples > 0 ? (_cpuSum / _timingSamples).ToString("0.00", Invariant) : "";
            string gpu = _timingSamples > 0 ? (_gpuSum / _timingSamples).ToString("0.00", Invariant) : "";

            _writer.WriteLine(string.Join(",",
                Time.realtimeSinceStartup.ToString("0.0", Invariant),
                _sceneName,
                _sceneObjects.ToString(Invariant),
                fps.ToString("0.0", Invariant),
                (_windowElapsed / _windowFrames * 1000.0f).ToString("0.00", Invariant),
                (_windowMaxFrame * 1000.0f).ToString("0.00", Invariant),
                cpu,
                gpu,
                (Profiler.GetTotalAllocatedMemoryLong() / Megabyte).ToString("0.0", Invariant),
                (Profiler.GetTotalReservedMemoryLong() / Megabyte).ToString("0.0", Invariant),
                (Profiler.GetMonoUsedSizeLong() / Megabyte).ToString("0.0", Invariant),
                (Profiler.GetMonoHeapSizeLong() / Megabyte).ToString("0.0", Invariant),
                (GC.CollectionCount(0) - _gcAtStart).ToString(Invariant),
                SystemInfo.batteryLevel.ToString("0.00", Invariant)));

            StartWindow();
        }

        private void StartWindow()
        {
            _windowStart    = Time.realtimeSinceStartup;
            _windowElapsed  = 0.0f;
            _windowMaxFrame = 0.0f;
            _windowFrames   = 0;
            _cpuSum = _gpuSum = 0.0;
            _timingSamples  = 0;
            if (_gcAtStart == 0) _gcAtStart = GC.CollectionCount(0);
        }

        private static string Clean(string value) => (value ?? "").Replace(',', ' ');
    }
}
