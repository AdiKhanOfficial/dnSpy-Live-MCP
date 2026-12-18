using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace dnSpy.Extension.MCP.Ngrok {
	sealed class NgrokManager : IDisposable {
		Process? ngrokProcess;
		string? publicUrl;
		int generation;
		public event Action? Changed;
		async Task Reconnect(int id,int port,string? authToken) {
			for(int n=1;n<=3;n++) {
				await Task.Delay(n*3000);
				if(id!=generation || IsRunning)return;
				Log("Reconnecting tunnel • attempt "+n);
				await Start(port,authToken,true);
				Changed?.Invoke();
				if(IsRunning)return;
			}
		}

		public event Action<string>? LogMessage;
		public string? PublicUrl => publicUrl;
		public bool IsRunning => ngrokProcess != null && !ngrokProcess.HasExited;

		public async Task<string?> Start(int port, string? authToken,bool retry=false) {
			if (IsRunning) return publicUrl;
			if(!retry)generation++;
			int id=generation;

			var ngrokPath = FindNgrok();
			if (ngrokPath == null) {
				Log("ngrok not found. Install it and add to PATH, or place ngrok.exe next to dnSpy.");
				return null;
			}

			try {
                var start = new ProcessStartInfo {
					FileName = ngrokPath,
					Arguments = $"http http://localhost:{port} --host-header=localhost:{port} --inspect=false --log=stdout",
					UseShellExecute = false,
					CreateNoWindow = true,
					RedirectStandardOutput = true,
					RedirectStandardError = true
				};
                if(!string.IsNullOrWhiteSpace(authToken))start.EnvironmentVariables["NGROK_AUTHTOKEN"]=authToken;
                ngrokProcess=Process.Start(start);

				if (ngrokProcess == null) {
					Log("Failed to start ngrok process.");
					return null;
				}

				ngrokProcess.BeginOutputReadLine();
				ngrokProcess.BeginErrorReadLine();
				ngrokProcess.Exited += (s, e) => {
					if(id!=generation || s!=ngrokProcess)return;
					Log("ngrok process exited.");
					Changed?.Invoke();
					if(!retry)_=Reconnect(id,port,authToken);
					publicUrl = null;
				};

				ngrokProcess.EnableRaisingEvents = true;
				Log("ngrok starting...");
				await Task.Delay(3000);
				var url=await GetNgrokUrl(port);
				if(id!=generation || !IsRunning)return null;
				publicUrl=url;

				if (publicUrl != null)
					Log($"ngrok tunnel active: {publicUrl}");
				else
					Log("ngrok started but could not get public URL. Check ngrok dashboard.");

				return publicUrl;
			}
			catch (Exception ex) {
				Log($"Failed to start ngrok: {ex.Message}");
				return null;
			}
		}

		public void Stop() {
			generation++;
			if (ngrokProcess != null && !ngrokProcess.HasExited) {
				try { ngrokProcess.Kill(); } catch { }
				ngrokProcess = null;
			}
			publicUrl = null;
			Log("ngrok stopped.");
		}

		async Task<string?> GetNgrokUrl(int port) {
			try {
				using (var client = new HttpClient()) {
					client.Timeout = TimeSpan.FromSeconds(5);
					var response = await client.GetStringAsync("http://127.0.0.1:4040/api/tunnels");
					var json = JObject.Parse(response);
					var tunnels = json["tunnels"] as JArray;
					return tunnels?.FirstOrDefault(t => t["proto"]?.ToString()=="https" &&
						Uri.TryCreate(t["config"]?["addr"]?.ToString(),UriKind.Absolute,out var dest) &&
						dest.IsLoopback && dest.Port==port)?["public_url"]?.ToString();
				}
			}
			catch {
				return null;
			}
		}

		string? FindNgrok() {
			var appDir = Path.GetDirectoryName(typeof(NgrokManager).Assembly.Location) ?? "";
			var localPath = Path.Combine(appDir, "ngrok.exe");
			if (File.Exists(localPath)) return localPath;

			var dnSpyDir = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule?.FileName ?? "") ?? "";
			localPath = Path.Combine(dnSpyDir, "ngrok.exe");
			if (File.Exists(localPath)) return localPath;

			var pathDirs = Environment.GetEnvironmentVariable("PATH")?.Split(';') ?? Array.Empty<string>();
			foreach (var dir in pathDirs) {
				var candidate = Path.Combine(dir.Trim(), "ngrok.exe");
				if (File.Exists(candidate)) return candidate;
			}
			return null;
		}

		void Log(string message) => LogMessage?.Invoke($"[{DateTime.Now:HH:mm:ss}] [ngrok] {message}");

		public void Dispose() => Stop();
	}
}
