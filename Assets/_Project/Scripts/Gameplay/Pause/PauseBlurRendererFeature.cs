using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Unomata.Gameplay
{
    public sealed class PauseBlurRendererFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader _shader;
        private Material _material;
        private BlurPass _pass;
        public override void Create()
        {
            CoreUtils.Destroy(_material);
            _material = _shader != null ? CoreUtils.CreateEngineMaterial(_shader) : null;
            _pass = _material != null ? new BlurPass(_material) : null;
        }
        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var camera = renderingData.cameraData.camera;
            if (_pass == null || !Application.isPlaying || camera.cameraType != CameraType.Game ||
                !camera.TryGetComponent<PauseBackgroundView>(out var view) || !view.NeedsCapture) return;
            _pass.Prepare(renderer, view);
            renderer.EnqueuePass(_pass);
        }
        protected override void Dispose(bool disposing) { CoreUtils.Destroy(_material); _material = null; _pass = null; }
        // URP's base feature has no OnDisable cleanup when an asset unloads or scripts reload.
        private void OnDisable() { Dispose(); }

        private sealed class BlurPass : ScriptableRenderPass
        {
            private static readonly int Scratch = Shader.PropertyToID("_UnomataPauseScratch");
            private static readonly int Downsampled = Shader.PropertyToID("_UnomataPauseDownsampled");
            private static readonly int Radius = Shader.PropertyToID("_Radius");
            private readonly Material _material;
            private ScriptableRenderer _renderer;
            private PauseBackgroundView _view;
            internal BlurPass(Material material)
            {
                _material = material;
                renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
                ConfigureInput(ScriptableRenderPassInput.Color);
            }
            internal void Prepare(ScriptableRenderer renderer, PauseBackgroundView view) { _renderer = renderer; _view = view; }
            public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
            {
                if (_view == null || !_view.NeedsCapture || _renderer == null) return;
                var target = _view.CaptureTexture;
                var command = CommandBufferPool.Get("UNOMATA pause blur");
                try
                {
                    _material.SetFloat(Radius, _view.BlurRadius);
                    command.GetTemporaryRT(Scratch, target.descriptor, FilterMode.Bilinear);
                    command.GetTemporaryRT(Downsampled, target.descriptor, FilterMode.Bilinear);
                    // Both blur axes must sample the same resolution; otherwise vertical blur
                    // uses downsampled texels while horizontal blur uses full-size camera texels.
                    command.Blit(_renderer.cameraColorTargetHandle.nameID, Downsampled);
                    command.Blit(Downsampled, Scratch, _material, 0);
                    command.Blit(Scratch, target, _material, 1);
                    command.ReleaseTemporaryRT(Scratch);
                    command.ReleaseTemporaryRT(Downsampled);
                    context.ExecuteCommandBuffer(command);
                    _view.MarkCaptured();
                }
                finally { CommandBufferPool.Release(command); }
            }
            public override void OnCameraCleanup(CommandBuffer command) { _renderer = null; _view = null; }
        }
    }
}
