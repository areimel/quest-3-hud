using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using Hud.Core;
using Unity.InferenceEngine;
using Unity.Jobs;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Hud
{
    /// <summary>
    /// The network a <see cref="DetectorModel"/> describes, on the Inference Engine, run a few layers
    /// per <see cref="Tick"/> as <see cref="DetectorBudget.Shared"/> allows. A frame is
    /// recognised as new by its texture reference, so the feed must alternate textures. A pass
    /// that fails is dropped and the next frame tried; several in a row stop the detector.
    /// </summary>
    public sealed class ObjectDetector : IObjectDetector
    {
        private const float MinConfidence = 0.35f;
        private const float IouThreshold = 0.45f;
        private const int MaxResults = 20;
        private const int MaxFailures = 3;

        // The grey that YOLO networks are trained to see around a letterboxed image.
        private static readonly Color32 Padding = new Color32(114, 114, 114, 255);

        private readonly List<Detection> _detections = new List<Detection>();
        private readonly List<string> _labels = new List<string>();
        private readonly Stopwatch _watch = new Stopwatch();

        private readonly RetryBudget _retries = new RetryBudget(MaxFailures);
        private readonly BackendType _backend;
        private readonly DetectorModel _model;

        private Worker _worker;
        private Tensor<float> _input;
        private Tensor<float> _result;   // a CPU copy of the output, owned here until published
        private Exception _readError;
        private float[] _raw;
        private RenderTexture _square;
        private Texture2D _grey;
        private float[] _expanded;
        private IEnumerator _schedule;
        private Texture _submitted;
        private int _contentWidth;
        private int _contentHeight;
        private bool _running;
        private bool _reading;           // a read-back is on its way; the worker must outlive it
        private bool _stale;
        private bool _disposed;

        /// <param name="backend">Where the network runs. Null picks the GPU, or in the editor the CPU.</param>
        /// <param name="model">The network. Null picks <see cref="DetectorModel.Shared"/>.</param>
        public ObjectDetector(BackendType? backend = null, DetectorModel model = null)
        {
            _model = model ?? DetectorModel.Shared;
            _backend = backend ?? (Application.isEditor ? BackendType.CPU : BackendType.GPUCompute);
        }

        /// <summary>Wearer-facing reason the detector does not work, or null.</summary>
        public string Problem { get; private set; }

        /// <summary>Changes with every finished detection.</summary>
        public int ResultId { get; private set; }

        /// <summary>Boxes of the last finished frame, normalised to that frame, best first.</summary>
        public IReadOnlyList<Detection> Detections => _detections;

        /// <summary>The texture <see cref="Detections"/> were computed from; null before the first result.</summary>
        public Texture ResultFrame { get; private set; }

        /// <summary>How many networks have been compiled and cached. For tests.</summary>
        public static int CompiledCount => DetectorModels.Count;

        /// <summary>True when no frame is being processed.</summary>
        public bool IsIdle => !_running;

        /// <summary>The name of a class, or "object" if unknown.</summary>
        public string Label(int classId)
        {
            var known = classId >= 0 && classId < _labels.Count && _labels[classId].Length > 0;
            return known ? _labels[classId] : "object";
        }

        /// <summary>
        /// One slice of work: advances the current run, and starts on <paramref name="frame"/> when
        /// idle and it is not the texture submitted last.
        /// </summary>
        public void Tick(Texture frame)
        {
            if (_disposed || Problem != null)
            {
                return;
            }

            if (_worker == null && !TrySetUp())
            {
                return;
            }

            try
            {
                if (_running)
                {
                    Advance(frame);
                }

                // The worker is not given new work while its last output is still being read.
                if (!_running && !_reading && frame != null && frame != _submitted)
                {
                    Submit(frame);
                }
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>Frees the worker, tensor and textures. Safe before setup and when repeated.</summary>
        public void Dispose()
        {
            _disposed = true;
            _running = false;
            _schedule = null;
            _readError = null;
            _result?.Dispose();
            _result = null;

            // A read-back in flight still reads the worker's output; Read frees these when it ends.
            if (!_reading)
            {
                FreeWorker();
            }

            if (_square != null)
            {
                _square.Release();
                Object.Destroy(_square);
                _square = null;
            }

            if (_grey != null)
            {
                Object.Destroy(_grey);
                _grey = null;
            }
        }

        private void FreeWorker()
        {
            _worker?.Dispose();
            _worker = null;
            _input?.Dispose();
            _input = null;
        }

        // One failed pass costs only itself. The reason is logged when it changes, never the data.
        private void Fail(Exception exception)
        {
            _running = false;
            _schedule = null;
            _submitted = null;
            if (_retries.Fail(exception.GetType().Name + ": " + exception.Message))
            {
                HudLog.Error("scan", exception);
            }

            if (_retries.Spent)
            {
                Problem = "The object detector stopped.";
            }
        }

        // A detector that cannot be set up will not work on a second try either.
        private bool TrySetUp()
        {
            try
            {
                return SetUp();
            }
            catch (Exception exception)
            {
                HudLog.Error("scan", exception);
                Problem = "The object detector stopped.";
                return false;
            }
        }

        private bool SetUp()
        {
            var network = DetectorModels.Get(_model);
            if (network == null)
            {
                Problem = "The object detector is missing.";
                return false;
            }

            var names = Resources.Load<TextAsset>("hud/scan/labels");
            _labels.Clear();
            if (names != null)
            {
                _labels.AddRange(Array.ConvertAll(names.text.Split('\n'), line => line.Trim()));
            }

            var size = _model.InputSize;
            _input = new Tensor<float>(new TensorShape(1, 3, size, size));
            _raw = new float[_model.RawValues];
            if (_model.YoloxHead)
            {
                _expanded = new float[_model.BoxCount * (4 + _model.ClassCount)];
            }

            _square = new RenderTexture(
                size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            _square.Create();
            _grey = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _grey.SetPixels32(new[] { Padding });
            _grey.Apply();
            _worker = new Worker(network, _backend);
            return true;
        }

        // Letterboxes the frame into the top-left of the square and starts a run on it.
        private void Submit(Texture frame)
        {
            var size = _model.InputSize;
            var scale = Mathf.Min((float)size / frame.width, (float)size / frame.height);
            _contentWidth = Mathf.Clamp(Mathf.RoundToInt(frame.width * scale), 1, size);
            _contentHeight = Mathf.Clamp(Mathf.RoundToInt(frame.height * scale), 1, size);

            var previous = RenderTexture.active;
            var content = RenderTexture.GetTemporary(
                _contentWidth, _contentHeight, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            try
            {
                Graphics.Blit(frame, content);
                Graphics.Blit(_grey, _square);

                // Texel rows count from the bottom, so this offset puts the image at the top.
                Graphics.CopyTexture(
                    content, 0, 0, 0, 0, _contentWidth, _contentHeight,
                    _square, 0, 0, 0, size - _contentHeight);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(content);
            }

            var order = _model.Bgr ? ChannelSwizzle.BGRA : ChannelSwizzle.RGBA; // RGBA is the default
            TextureConverter.ToTensor(_square, _input, new TextureTransform().SetChannelSwizzle(order));
            _worker.SetInput(0, _input);
            _schedule = _worker.ScheduleIterable();
            _submitted = frame;
            _stale = false;
            _running = true;
        }

        // Schedules more layers, or once they are all scheduled, waits for the copy of the result.
        private void Advance(Texture frame)
        {
            // A different frame while running means the feed restarted.
            _stale |= frame != _submitted;

            if (_schedule != null)
            {
                ScheduleSlice();
                return;
            }

            if (_readError != null)
            {
                var error = _readError;
                _readError = null;
                throw error;
            }

            if (_result == null)
            {
                return;
            }

            _running = false;
            var result = _result;
            _result = null;
            try
            {
                if (_stale)
                {
                    // The feed may have refilled this texture, so let it be submitted again.
                    _submitted = null;
                    return;
                }

                Publish(result);
            }
            finally
            {
                result.Dispose();
            }
        }

        private void ScheduleSlice()
        {
            var budget = DetectorBudget.Shared;
            _watch.Restart();
            for (var layer = 0; layer < budget.Layers; layer++)
            {
                if (!_schedule.MoveNext())
                {
                    _schedule = null;
                    Read((Tensor<float>)_worker.PeekOutput()); // owned by the worker
                    break;
                }

                if (_watch.Elapsed.TotalMilliseconds >= budget.Milliseconds)
                {
                    break;
                }
            }

            // CPU jobs may not start on their own before the next poll.
            JobHandle.ScheduleBatchedJobs();
        }

        /// <summary>
        /// Fetches a copy of the output without blocking a frame. The copy has the tensor's own
        /// length; the buffer behind a GPU tensor is recycled and may be longer, so it is not read
        /// directly.
        /// </summary>
        private async void Read(Tensor<float> output)
        {
            _reading = true;
            Tensor copy = null;
            Exception error = null;
            try
            {
                copy = await output.ReadbackAndCloneAsync();
            }
            catch (Exception exception)
            {
                error = exception;
            }

            _reading = false;
            if (_disposed)
            {
                copy?.Dispose();
                FreeWorker();
                return;
            }

            // A pass that failed meanwhile has moved on; its copy is of no use.
            if (!_running)
            {
                copy?.Dispose();
                return;
            }

            _result = copy as Tensor<float>;
            if (_result == null)
            {
                copy?.Dispose();
                _readError = error ?? new InvalidOperationException("The detector gave no output.");
            }
        }

        private void Publish(Tensor<float> result)
        {
            var values = result.AsReadOnlyNativeArray();
            if (values.Length != _raw.Length)
            {
                throw new InvalidOperationException(
                    $"Expected {_raw.Length} output values, got {values.Length}.");
            }

            values.CopyTo(_raw);
            var boxes = _raw;
            if (_model.YoloxHead)
            {
                YoloxHead.Expand(_raw, _model.InputSize, _model.ClassCount, _expanded);
                boxes = _expanded;
            }

            // Dividing by the content size, not the square's, normalises to the camera image.
            DetectionDecoder.Decode(
                boxes, _model.BoxCount, _model.ClassCount, !_model.YoloxHead,
                _contentWidth, _contentHeight, MinConfidence, _detections);
            DetectionDecoder.NonMaxSuppress(_detections, IouThreshold, MaxResults);
            _retries.Succeed();
            ResultFrame = _submitted;
            ResultId++;
        }
    }
}
