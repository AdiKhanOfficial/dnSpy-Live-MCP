using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace dnSpy.Extension.MCP.Server {
	sealed class McpHttpServer : IDisposable {
		readonly McpToolHandler toolHandler;
		readonly ConcurrentDictionary<string, SseClient> sseClients = new ConcurrentDictionary<string, SseClient>();
		HttpListener? listener;
		CancellationTokenSource? cts;
		int port;
		readonly object keyGate=new object();
        readonly string keyPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"dnSpy","mcp-url-v1.bin");
        string accessKey="";
        long created;
        public int Rotation {get;private set;}
        public int ClientCount=>sseClients.Count;
        public string Endpoint(string root) { lock(keyGate)return root.TrimEnd('/')+"/sse/"+accessKey; }
        public bool Due => Rotation>0 && DateTime.UtcNow.Ticks-created>=TimeSpan.FromHours(Rotation==1?1:Rotation==2?24:168).Ticks;
        static string Generate(){
            var bytes=new byte[32];
            using(var rng=System.Security.Cryptography.RandomNumberGenerator.Create())rng.GetBytes(bytes);
            return BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
        }
        void SaveKey(string key,long when,int interval){
            Directory.CreateDirectory(Path.GetDirectoryName(keyPath)!);
            string tmp=keyPath+"."+Guid.NewGuid().ToString("N");
            var bytes=Encoding.UTF8.GetBytes(key+"|"+when+"|"+interval);
            try {
                File.WriteAllBytes(tmp,System.Security.Cryptography.ProtectedData.Protect(bytes,null,System.Security.Cryptography.DataProtectionScope.CurrentUser));
                if(File.Exists(keyPath))File.Replace(tmp,keyPath,null);
                else File.Move(tmp,keyPath);
            } finally {if(File.Exists(tmp))File.Delete(tmp);}
        }
        void LoadKey(){
            if(File.Exists(keyPath)){
                var parts=Encoding.UTF8.GetString(System.Security.Cryptography.ProtectedData.Unprotect(File.ReadAllBytes(keyPath),null,System.Security.Cryptography.DataProtectionScope.CurrentUser)).Split('|');
                if(parts.Length!=3 || !System.Text.RegularExpressions.Regex.IsMatch(parts[0],"^[0-9a-f]{64}$"))throw new InvalidDataException();
                created=long.Parse(parts[1]);Rotation=int.Parse(parts[2]);accessKey=parts[0];
            }
            if(accessKey.Length==0 || Due)Rotate();
        }
        public void SetRotation(int value){
            lock(keyGate){
                if(value<0 || value>3)return;
                long now=DateTime.UtcNow.Ticks;
                SaveKey(accessKey,now,value);created=now;Rotation=value;
            }
        }
        public void Rotate(){
            SseClient[] old;
            lock(keyGate){
                var next=Generate();long now=DateTime.UtcNow.Ticks;
                SaveKey(next,now,Rotation); accessKey=next;created=now;
                old=System.Linq.Enumerable.ToArray(sseClients.Values);
                sseClients.Clear();
                foreach(var c in old)c.Revoke();
                toolHandler.Cancel();
            }
            foreach(var c in old)c.Dispose();
            Log("URL key rotated • previous sessions revoked");
        }
        bool ValidPath(string path){
            if(Due || accessKey.Length!=64 || path.Length!=69 || !path.StartsWith("/sse/",StringComparison.Ordinal))return false;
            int mismatch=0;
            for(int i=0;i<64;i++)mismatch|=accessKey[i]^path[i+5];
            return mismatch==0;
        }
        static void Reject(HttpListenerResponse r){r.StatusCode=401;r.Close();}
        public event Action<string>? LogMessage;
		public event Action<bool>? ServerStateChanged;
		public bool IsRunning => listener?.IsListening == true;
		public int Port => port;
		public string LocalUrl => $"http://localhost:{port}";

		public McpHttpServer(McpToolHandler toolHandler) {
			this.toolHandler = toolHandler;
			
            LoadKey();
		}

		public void Start(int port) {
			if (IsRunning) return;
			this.port = port;

			cts?.Cancel();
			cts?.Dispose();
			var oldListener = listener;
			listener = null;
			try { oldListener?.Close(); } catch { }

			cts = new CancellationTokenSource();
			var newListener = new HttpListener();
			newListener.Prefixes.Add($"http://localhost:{port}/");
            try { newListener.Start(); }
            catch { newListener.Close(); throw; }
            listener = newListener;
			Task.Run(() => AcceptLoop(cts.Token));
			Log($"MCP Server started on http://localhost:{port}");
			ServerStateChanged?.Invoke(true);
		}

		public void Stop() {
			if (!IsRunning) return;
			cts?.Cancel();
			foreach (var client in sseClients.Values)
				client.Dispose();
			sseClients.Clear();
			var l = listener;
			listener = null;
			try { l?.Close(); } catch { }
			Log("MCP Server stopped");
			ServerStateChanged?.Invoke(false);
		}

		async Task AcceptLoop(CancellationToken token) {
			while (!token.IsCancellationRequested && listener?.IsListening == true) {
				try {
					var ctx = await listener.GetContextAsync().ConfigureAwait(false);
					_ = Task.Run(() => HandleRequest(ctx, token));
				}
				catch (ObjectDisposedException) { break; }
				catch (HttpListenerException) { break; }
				catch (Exception ex) {
					Log($"Accept error: {ex.Message}");
				}
			}
		}

		async Task HandleRequest(HttpListenerContext ctx, CancellationToken token) {
			var path = ctx.Request.Url?.AbsolutePath ?? "/";
			try {
				if(ctx.Request.RemoteEndPoint == null || !IPAddress.IsLoopback(ctx.Request.RemoteEndPoint.Address) || ctx.Request.Headers["Origin"] != null) { ctx.Response.StatusCode=403; ctx.Response.Close(); return; }

				if (ctx.Request.HttpMethod == "OPTIONS") {
					ctx.Response.StatusCode = 204;
					ctx.Response.Close();
					return;
				}

				ctx.Response.Headers.Set("Cache-Control","no-store");
                if ((path == "/sse" || path.StartsWith("/sse/",StringComparison.Ordinal)) && ctx.Request.HttpMethod == "GET") {
					if (token.IsCancellationRequested) { ctx.Response.StatusCode=401; ctx.Response.Close(); return; }
					await HandleSseConnect(ctx, token);
				}
				else if (path == "/message" && ctx.Request.HttpMethod == "POST") {
					await HandleMessage(ctx);
				}
				else if ((path == "/" || path == "/health") && ctx.Request.HttpMethod == "GET") {
					await HandleHealthCheck(ctx);
				}
				else {
					ctx.Response.StatusCode = 404;
					var body = Encoding.UTF8.GetBytes("{\"error\":\"Not found\"}");
					ctx.Response.ContentType = "application/json";
					ctx.Response.ContentLength64 = body.Length;
					await ctx.Response.OutputStream.WriteAsync(body, 0, body.Length);
					ctx.Response.Close();
				}
			}
			catch (Exception ex) {
				Log("Request error • " + ex.GetType().Name);
				try {
					ctx.Response.StatusCode = 500;
					ctx.Response.Close();
				}
				catch { }
			}
		}

		async Task HandleHealthCheck(HttpListenerContext ctx) {
			var info = new {
				name = "dnSpy MCP Server",
				version = "1.0.0",
				status = "running",
				clients = sseClients.Count,
				endpoints = new { sse = "/sse/{key}", message = "/message" }
			};
			var json = JsonConvert.SerializeObject(info);
			var body = Encoding.UTF8.GetBytes(json);
			ctx.Response.StatusCode = 200;
			ctx.Response.ContentType = "application/json";
			ctx.Response.ContentLength64 = body.Length;
			await ctx.Response.OutputStream.WriteAsync(body, 0, body.Length);
			ctx.Response.Close();
		}

		async Task HandleSseConnect(HttpListenerContext ctx, CancellationToken token) {
			lock(keyGate){if(!ValidPath(ctx.Request.Url!.AbsolutePath)){Reject(ctx.Response);return;}}
            var sessionId = Guid.NewGuid().ToString("N");


			var resp = ctx.Response;
			resp.StatusCode = 200;
			resp.ContentType = "text/event-stream";
			resp.Headers.Set("Cache-Control", "no-store");
			resp.Headers.Set("Connection", "keep-alive");
			resp.SendChunked = true;

			var host = ctx.Request.Headers["Host"] ?? $"localhost:{port}";
			var scheme = "http";
			var forwardedHost = ctx.Request.Headers["X-Forwarded-Host"];
			var forwardedProto = ctx.Request.Headers["X-Forwarded-Proto"];
			if (!string.IsNullOrEmpty(forwardedHost))
				host = forwardedHost;
			if (!string.IsNullOrEmpty(forwardedProto))
				scheme = forwardedProto;
			else if (host.Contains(".ngrok"))
				scheme = "https";
			var endpointUrl = $"{scheme}://{host}/message?sessionId={sessionId}";

			var client = new SseClient(resp, sessionId);
			lock(keyGate){
                if(token.IsCancellationRequested || !ValidPath(ctx.Request.Url!.AbsolutePath)){Reject(resp);return;}
                sseClients[sessionId] = client;
            }

			Log("Client connected");


			try {
				await client.SendEvent("endpoint", endpointUrl);
				while (!token.IsCancellationRequested && client.IsConnected) {
					await Task.Delay(15000, token);
					await client.SendEvent("ping", "");
				}
			}
			catch (OperationCanceledException) { }
			catch { }
			finally {
				sseClients.TryRemove(sessionId, out _);
				client.Dispose();
				Log("Client disconnected");
			}
		}

		async Task HandleMessage(HttpListenerContext ctx) {
			var sessionId = ctx.Request.QueryString["sessionId"];
			if (Due || string.IsNullOrEmpty(sessionId) || !sseClients.TryGetValue(sessionId, out var client) || !client.IsConnected) {
				ctx.Response.StatusCode = 400;
				var err = Encoding.UTF8.GetBytes("{\"error\":\"Invalid session\"}");
				ctx.Response.ContentType = "application/json";
				ctx.Response.ContentLength64 = err.Length;
				await ctx.Response.OutputStream.WriteAsync(err, 0, err.Length);
				ctx.Response.Close();
				return;
			}

			string requestBody;
			using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
				requestBody = await reader.ReadToEndAsync();


			ctx.Response.StatusCode = 202;
			ctx.Response.ContentType = "text/plain";
			var accepted = Encoding.UTF8.GetBytes("Accepted");
			ctx.Response.ContentLength64 = accepted.Length;
			await ctx.Response.OutputStream.WriteAsync(accepted, 0, accepted.Length);
			ctx.Response.Close();

			var response = await ProcessJsonRpc(requestBody, client);
			if (response != null) {

				await client.SendEvent("message", response);
			}
		}

		async Task<string?> ProcessJsonRpc(string requestBody, SseClient client) {
			try {
				var request = JObject.Parse(requestBody);
				var method = request["method"]?.ToString();
				var id = request["id"];
				var @params = request["params"] as JObject;


				if (id == null) return null;

				JObject result;
				switch (method) {
					case "initialize":
						result = HandleInitialize(@params);
						break;
					case "tools/list":
						result = toolHandler.ListTools();
						break;
					case "tools/call":
						if (!client.Reserve(id.ToString())) return JsonConvert.SerializeObject(new { jsonrpc="2.0", id, error=new { code=-32600, message="Duplicate call ID" } });
						var progressToken = @params?["_meta"]?["progressToken"];
						async Task Progress(int step) {
							if (progressToken != null) await client.SendEvent("message",JsonConvert.SerializeObject(new { jsonrpc="2.0", method="notifications/progress", @params=new { progressToken, progress=step,total=2 } }));
						}
						await Progress(1);
						result = await toolHandler.RunAsync(@params, () => client.IsConnected && !Due);
						await Progress(2);
						break;
					default:
						return JsonConvert.SerializeObject(new {
							jsonrpc = "2.0",
							id = id,
							error = new { code = -32601, message = $"Method not found: {method}" }
						});
				}

				return JsonConvert.SerializeObject(new {
					jsonrpc = "2.0",
					id = id,
					result = result
				});
			}
			catch (Exception ex) {
				Log("JSON-RPC error • " + ex.GetType().Name);
				return null;
			}
		}

		JObject HandleInitialize(JObject? @params) {
			Log("Client initialized successfully");
			return JObject.FromObject(new {
				protocolVersion = "2024-11-05",
				capabilities = new {
					tools = new { listChanged = false }
				},
				serverInfo = new {
					name = "dnSpy MCP Server",
					version = "1.0.0"
				}
			});
		}

		

		void Log(string message) => LogMessage?.Invoke($"[{DateTime.Now:HH:mm:ss}] {message}");

		public void Dispose() {
			Stop();
			cts?.Dispose();
			cts = null;
		}
	}

	sealed class SseClient : IDisposable {
		readonly HttpListenerResponse response;
		readonly StreamWriter writer;
		public string SessionId { get; }
		public volatile bool IsConnected=true;
        public void Revoke()=>IsConnected=false;

		public SseClient(HttpListenerResponse response, string sessionId) {
			this.response = response;
			SessionId = sessionId;
			writer = new StreamWriter(response.OutputStream, new UTF8Encoding(false)) { AutoFlush = true };
		}

		readonly SemaphoreSlim sendLock = new SemaphoreSlim(1,1);
		readonly System.Collections.Generic.Queue<string> recent = new System.Collections.Generic.Queue<string>();
		public bool Reserve(string id) {
			lock(recent) {
				if(recent.Contains(id)) return false;
				recent.Enqueue(id);
				if(recent.Count>512) recent.Dequeue();
				return true;
			}
		}
		public async Task SendEvent(string eventType, string data) {
			if (!IsConnected) return;
			await sendLock.WaitAsync();
			try {
				await writer.WriteAsync($"event: {eventType}\ndata: {data}\n\n");
				await writer.FlushAsync();
			}
			catch {
				IsConnected = false;
			}
			finally { sendLock.Release(); }
		}

		public void Dispose() {
			IsConnected = false;
			try { writer.Dispose(); } catch { }
			try { response.Close(); } catch { }
		}
	}
}
