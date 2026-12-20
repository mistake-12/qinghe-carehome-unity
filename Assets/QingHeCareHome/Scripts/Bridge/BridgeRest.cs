using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using QingHeCareHome.Core;
using UnityEngine.Networking;

namespace QingHeCareHome.Bridge
{
    public sealed class BridgeRest : IDisposable
    {
        private readonly string root;
        private readonly HashSet<UnityWebRequest> pending = new HashSet<UnityWebRequest>();
        private bool disposed;
        internal BridgeRest(string url) { root = LocalBridgeEndpoint.Validate(url, "http").AbsoluteUri.TrimEnd('/'); }

        public IEnumerator Health(Action<HealthStatusDto> ok, Action<BridgeErrorDto> fail) => Get("/health", ok, fail);
        public IEnumerator Arms(Action<ArmsCatalogDto> ok, Action<BridgeErrorDto> fail) => Get("/arms", ok, fail);
        public IEnumerator State(Action<StateResponseDto> ok, Action<BridgeErrorDto> fail) => Get("/state?include_static=true", ok, fail);
        public IEnumerator Frame(Action<SimulationFrameDto> ok, Action<BridgeErrorDto> fail) => Get("/state", ok, fail);
        public IEnumerator Memories(Action<VisitMemoryDto> ok, Action<BridgeErrorDto> fail) =>
            Get("/visits/memory", ok, fail);
        public IEnumerator Dreams(Action<DreamCatalogDto> ok, Action<BridgeErrorDto> fail) => Get("/dreams", ok, fail);
        public IEnumerator Dream(string id, Action<AgentDreamBundleDto> ok, Action<BridgeErrorDto> fail) =>
            Get("/dreams/" + Uri.EscapeDataString(id), ok, fail);
        public IEnumerator Config(Action<RuntimeBridgeConfigDto> ok, Action<BridgeErrorDto> fail) => Get("/config", ok, fail);
        public IEnumerator UpdateConfig(Dictionary<string, object> changes, Action<ConfigResponseDto> ok, Action<BridgeErrorDto> fail)
        {
            return Post("/config", changes, ok, fail);
        }

        public IEnumerator RoleplayDialogue(RoleplayDialogueChoiceDto choice, Action<RoleplayDialogueOutcomeDto> ok, Action<BridgeErrorDto> fail) =>
            Post("/api/v1/roleplay/dialogue", choice, ok, fail);

        private IEnumerator Post<T>(string path, object changes, Action<T> ok, Action<BridgeErrorDto> fail)
        {
            var request = new UnityWebRequest(root + path, "POST");
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(ContractJsonMapper.Write(changes)));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            return Run(request, ok, fail);
        }

        private IEnumerator Get<T>(string path, Action<T> ok, Action<BridgeErrorDto> fail) =>
            Run(UnityWebRequest.Get(root + path), ok, fail);

        private IEnumerator Run<T>(UnityWebRequest request, Action<T> ok, Action<BridgeErrorDto> fail)
        {
            if (disposed) { request.Dispose(); yield break; }
            pending.Add(request);
            try
            {
                request.timeout = typeof(T) == typeof(RoleplayDialogueOutcomeDto) ? 180 : 8;
                request.redirectLimit = 0;
                yield return request.SendWebRequest();
                if (disposed) yield break;
                if (request.result == UnityWebRequest.Result.Success)
                {
                    T result;
                    try { result = ContractJsonMapper.Read<T>(request.downloadHandler.text); }
                    catch (FormatException)
                    {
                        fail?.Invoke(new BridgeErrorDto { code = "VALIDATION_ERROR", message = "Invalid bridge response." });
                        yield break;
                    }
                    ok?.Invoke(result);
                }
                else fail?.Invoke(new BridgeErrorDto { code = "HTTP_" + request.responseCode, message = request.error });
            }
            finally
            {
                if (pending.Remove(request)) request.Dispose();
            }
        }

        public void Dispose()
        {
            disposed = true;
            foreach (var request in pending) Abort(request);
            pending.Clear();
        }

        private static void Abort(UnityWebRequest request)
        {
            request.Abort();
            request.Dispose();
        }
    }
}
