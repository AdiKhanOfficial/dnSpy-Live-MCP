using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using dnSpy.Contracts.MVVM;
using dnSpy.Extension.MCP.Ngrok;
using dnSpy.Extension.MCP.Server;

namespace dnSpy.Extension.MCP.UI {
	sealed class McpViewModel : ViewModelBase, IDisposable {
		readonly McpHttpServer server;
		readonly McpToolHandler toolHandler;
		readonly NgrokManager ngrok;

		public McpViewModel(McpToolHandler toolHandler) {
			this.toolHandler = toolHandler;
			server = new McpHttpServer(toolHandler);
			ngrok = new NgrokManager();
            timer.Interval=TimeSpan.FromSeconds(5);
            timer.Tick+=(s,e)=>{if(server.Due)Rotate();};
            timer.Start();

			

			toolHandler.Activity += AddLog;
			server.LogMessage += msg => AddLog(msg);
			server.ServerStateChanged += running => Application.Current.Dispatcher.Invoke(() => {
				OnPropertyChanged(nameof(StatusText));
				OnPropertyChanged(nameof(StatusColor));
				OnPropertyChanged(nameof(CanStart));
				OnPropertyChanged(nameof(CanStop));
				OnPropertyChanged(nameof(CanStartNgrok));
				OnPropertyChanged(nameof(LocalUrl));
				OnPropertyChanged(nameof(McpConfigJson));
				OnPropertyChanged(nameof(ShowConfig));
			});
			ngrok.Changed += () => Application.Current.Dispatcher.InvokeAsync(() => {
				OnPropertyChanged(nameof(NgrokUrl)); OnPropertyChanged(nameof(Tunnel)); OnPropertyChanged(nameof(TunnelColor));
				OnPropertyChanged(nameof(CanStartNgrok));
				OnPropertyChanged(nameof(CanStopNgrok));
				OnPropertyChanged(nameof(McpConfigJson));
			});
			ngrok.LogMessage += msg => AddLog(msg);

			StartCommand = new RelayCommand(a => DoStart());
			StopCommand = new RelayCommand(a => DoStop());
			StartNgrokCommand = new RelayCommand(a => DoStartNgrok());
			StopNgrokCommand = new RelayCommand(a => DoStopNgrok());
			CopyLocalUrlCommand = new RelayCommand(a => CopyToClipboard(server.Endpoint(server.IsRunning?server.LocalUrl:"http://localhost:"+port)));
			CopyNgrokUrlCommand = new RelayCommand(a => {if(ngrok.PublicUrl!=null)CopyToClipboard(server.Endpoint(ngrok.PublicUrl));});
			CopyConfigCommand = new RelayCommand(a => CopyToClipboard(McpConfigJson));
		}

		public sealed class Entry {
			public string Time { get; } = DateTime.Now.ToString("HH:mm:ss.fff");
			public string Label { get; }
			public string Message { get; }
			public string Tint { get; }
			public string Duration {get;} = "";
			public Entry(string msg) {
				Message = System.Text.RegularExpressions.Regex.Replace(msg, @"^\[\d\d:\d\d:\d\d\]\s*", "");
				var match=System.Text.RegularExpressions.Regex.Match(Message,@"\s+•\s+(\d+ ms)$");
				if(match.Success){ Duration=match.Groups[1].Value; Message=Message.Substring(0,match.Index); }
				if(Message.StartsWith("Done ") || Message.StartsWith("Running ")) {
					var title=Message.Substring(Message.IndexOf(' ')+1).Replace('_',' ');
					if(title.Length>0) Message=char.ToUpperInvariant(title[0])+title.Substring(1);
				}
				var lower = msg.ToLowerInvariant();
				bool bad = lower.Contains("error") || lower.Contains("fail") || lower.Contains("invalid") || lower.Contains("blocked");
				Label = bad ? "ERROR" : msg.Contains("Running ") ? "LIVE" : msg.Contains("Done ") || msg.Contains("Client connected") ? "OK" : "INFO";
				Tint = bad ? "#FF8282" : Label == "LIVE" ? "#EFC26C" : Label == "OK" ? "#77DF81" : "#91CCFF";
			}
		}
		public ObservableCollection<Entry> LogEntries { get; } = new ObservableCollection<Entry>();
		readonly System.Windows.Threading.DispatcherTimer timer=new System.Windows.Threading.DispatcherTimer();
        public int Rotation {
            get=>server.Rotation;
            set {
                if(value<0 || value==server.Rotation)return;
                try {server.SetRotation(value);AddLog("Auto rotation • "+new[]{"Off","Hourly","Daily","Weekly"}[value]);}
                catch(Exception){AddLog("Failed to save rotation settings");Application.Current.Dispatcher.InvokeAsync(()=>OnPropertyChanged(nameof(Rotation)));}
            }
        }
        void Rotate(){
            try {
                server.Rotate();
                foreach(var name in new[]{"LocalUrl","NgrokUrl","McpConfigJson","Clients","Connection"})OnPropertyChanged(name);
            }catch(Exception){AddLog("Failed to rotate key • check Windows profile storage");}
        }
		public string Clients => server.ClientCount+" client"+(server.ClientCount==1?"":"s");
		public string Connection => server.ClientCount>0?"Connected":server.IsRunning?"Listening":"Stopped";
		public string Tunnel => ngrok.PublicUrl!=null?"Connected":ngrok.IsRunning?"Connecting":"Disconnected";
		public string TunnelColor => ngrok.PublicUrl!=null?"#73DB80":"#929292";
		public string Errors => System.Linq.Enumerable.Count(LogEntries,e=>e.Label=="ERROR")+" errors";
		public int Mode { get => toolHandler.Mode; set => toolHandler.Mode = value; }
		public bool ReadOnly => toolHandler.ReadOnly;
        static readonly string[] Policies={"Read only","Ask before edits","Ask every time","Auto approve all"};
        public int Permission {
            get => toolHandler.Permission;
            set {
                if(value<0 || value>=Policies.Length || value==Permission)return;
                if(value==3 && MessageBox.Show("Anyone holding the URL can edit, overwrite files and capture the dnSpy window without further prompts, even while the panel is hidden. Enable until Stop or exit?", "Auto approve all", MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) {
                    Application.Current.Dispatcher.InvokeAsync(()=>OnPropertyChanged(nameof(Permission)));
                    return;
                }
                toolHandler.Cancel();
                toolHandler.Permission=value;
                OnPropertyChanged(nameof(Permission));
                OnPropertyChanged(nameof(ReadOnly));
                CommandManager.InvalidateRequerySuggested();
                AddLog("Permissions • "+Policies[value]);
            }
        }
		public bool Paused { get => toolHandler.Paused; set { toolHandler.Paused = value; AddLog(value ? "Paused • new calls blocked" : "Resumed"); } }
		public ICommand HistoryCommand => new RelayCommand(a=>toolHandler.LocalHistory(a as string ?? ""),a=>!ReadOnly && !Paused);
		public ICommand CancelCommand => new RelayCommand(a => { toolHandler.Cancel(); AddLog("Cancellation requested"); });
		public ICommand ClearCommand => new RelayCommand(a => { LogEntries.Clear(); OnPropertyChanged(nameof(Errors)); });
		
		public string Timeout { get => toolHandler.TimeoutSeconds.ToString(); set { if(int.TryParse(value,out var n) && n>=5 && n<=600) toolHandler.TimeoutSeconds=n; } }
		public ICommand RotateCommand => new RelayCommand(a => {
            if(MessageBox.Show("Disconnect all MCP clients and replace both URLs now? Update your clients with the new URL.","Rotate URL key",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes)Rotate();
        });

		public string Port {
			get => port;
			set {
				if (port != value) {
					port = value;
					OnPropertyChanged(nameof(Port));
					OnPropertyChanged(nameof(McpConfigJson));
				}
			}
		}
		string port = "3100";

		public string NgrokAuthToken {
			get => ngrokAuthToken;
			set {
				if (ngrokAuthToken != value) {
					ngrokAuthToken = value;
					OnPropertyChanged(nameof(NgrokAuthToken));
					
				}
			}
		}
		string ngrokAuthToken = "";

		public string StatusText => server.IsRunning ? "Running" : "Stopped";
		public Brush StatusColor => server.IsRunning
			? new SolidColorBrush(Color.FromRgb(0x79, 0xDE, 0x84))
			: new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));

		public string LocalUrl => server.IsRunning ? server.LocalUrl+"/sse/••••••" : "(not running)";

		public string NgrokUrl {
			get => ngrok.PublicUrl==null?"(not connected)":ngrok.PublicUrl+"/sse/••••••";
		}

		public bool CanStart => !server.IsRunning;
		public bool CanStop => server.IsRunning;
		public bool CanStartNgrok => server.IsRunning && !ngrok.IsRunning;
		public bool CanStopNgrok => ngrok.IsRunning;
		public bool ShowConfig => server.IsRunning;

		public string McpConfigJson {
			get {
				var url = ngrok.PublicUrl ?? (server.IsRunning ? server.LocalUrl : "http://localhost:" + port);
				return "{\n" +
					"  \"mcpServers\": {\n" +
					"    \"dnspy\": {\n" +
					$"      \"url\": \"{server.Endpoint(url)}\"\n" +
					"    }\n" +
					"  }\n" +
					"}";
			}
		}

		public ICommand StartCommand { get; }
		public ICommand StopCommand { get; }
		public ICommand StartNgrokCommand { get; }
		public ICommand StopNgrokCommand { get; }
		public ICommand CopyLocalUrlCommand { get; }
		public ICommand CopyNgrokUrlCommand { get; }
		public ICommand CopyConfigCommand { get; }

		void DoStart() {
			if (!int.TryParse(port, out var p) || p < 1 || p > 65535) {
				AddLog("Invalid port number.");
				return;
			}
			try {
				server.Start(p);
			}
			catch (Exception ex) {
				AddLog($"Failed to start: {ex.Message}");
			}
		}

		void DoStop() {
            Permission=0;
			toolHandler.Cancel();
			ngrok.Stop();
			server.Stop();
			OnPropertyChanged(nameof(NgrokUrl)); OnPropertyChanged(nameof(Tunnel)); OnPropertyChanged(nameof(TunnelColor));
			OnPropertyChanged(nameof(CanStartNgrok));
			OnPropertyChanged(nameof(CanStopNgrok));
			OnPropertyChanged(nameof(McpConfigJson));
		}

		async void DoStartNgrok() {
			if (!int.TryParse(port, out var p)) return;
			await ngrok.Start(p, string.IsNullOrWhiteSpace(ngrokAuthToken) ? null : ngrokAuthToken);
			OnPropertyChanged(nameof(NgrokUrl)); OnPropertyChanged(nameof(Tunnel)); OnPropertyChanged(nameof(TunnelColor));
			OnPropertyChanged(nameof(CanStartNgrok));
			OnPropertyChanged(nameof(CanStopNgrok));
			OnPropertyChanged(nameof(McpConfigJson));
			OnPropertyChanged(nameof(ShowConfig));
		}

		void DoStopNgrok() {
			ngrok.Stop();
			OnPropertyChanged(nameof(NgrokUrl)); OnPropertyChanged(nameof(Tunnel)); OnPropertyChanged(nameof(TunnelColor));
			OnPropertyChanged(nameof(CanStartNgrok));
			OnPropertyChanged(nameof(CanStopNgrok));
			OnPropertyChanged(nameof(McpConfigJson));
		}

		void AddLog(string message) {
			Application.Current.Dispatcher.InvokeAsync(() => {
				LogEntries.Add(new Entry(message));
				foreach(var key in new[]{"Clients","Connection","Tunnel","TunnelColor","Errors"}) OnPropertyChanged(key);
				while (LogEntries.Count > 500)
					LogEntries.RemoveAt(0);
			});
		}

		void CopyToClipboard(string text) {
			try { Clipboard.SetText(text); }
			catch { }
		}

		public void Dispose() {
			toolHandler.Cancel();
			timer.Stop();
            ngrok.Dispose();
			server.Dispose();
		}
	}
}
