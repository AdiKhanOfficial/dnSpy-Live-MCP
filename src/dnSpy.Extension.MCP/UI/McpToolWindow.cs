using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Windows;
using System.Windows.Input;
using dnSpy.Contracts.Controls;
using dnSpy.Contracts.Decompiler;
using dnSpy.Contracts.Documents.Tabs;
using dnSpy.Contracts.Extension;
using dnSpy.Contracts.Menus;
using dnSpy.Contracts.MVVM;
using dnSpy.Contracts.ToolWindows;
using dnSpy.Contracts.ToolWindows.App;
using dnSpy.Extension.MCP.Server;

namespace dnSpy.Extension.MCP.UI {
	[ExportAutoLoaded]
	sealed class McpToolWindowLoader : IAutoLoaded {
		public static readonly RoutedCommand ShowMcpWindow = new RoutedCommand("ShowMcpWindow", typeof(McpToolWindowLoader));

		[ImportingConstructor]
		McpToolWindowLoader(IWpfCommandService wpfCommandService, IDsToolWindowService toolWindowService) {
			var cmds = wpfCommandService.GetCommands(ControlConstants.GUID_MAINWINDOW);
			cmds.Add(ShowMcpWindow, new RelayCommand(a => toolWindowService.Show(McpToolWindowContent.THE_GUID)));
			cmds.Add(ShowMcpWindow, ModifierKeys.Control | ModifierKeys.Alt, Key.M);
		}
	}

	[ExportMenuItem(OwnerGuid = MenuConstants.APP_MENU_VIEW_GUID, Header = "MCP Server Panel", InputGestureText = "Ctrl+Alt+M", Group = MenuConstants.GROUP_APP_MENU_VIEW_WINDOWS, Order = 3000)]
	sealed class ShowMcpWindowCommand : MenuItemCommand {
		ShowMcpWindowCommand() : base(McpToolWindowLoader.ShowMcpWindow) { }
	}

	[Export(typeof(IToolWindowContentProvider))]
	sealed class McpToolWindowContentProvider : IToolWindowContentProvider {
		readonly IDocumentTabService documentTabService;
		readonly IDecompilerService decompilerService;
		readonly IEnumerable<Lazy<IMenuItem>> commands;
		McpToolWindowContent? content;

		[ImportingConstructor]
		McpToolWindowContentProvider(IDocumentTabService documentTabService, IDecompilerService decompilerService, [ImportMany] IEnumerable<Lazy<IMenuItem>> commands) {
			this.commands = commands;
			this.documentTabService = documentTabService;
			this.decompilerService = decompilerService;
		}

		public IEnumerable<ToolWindowContentInfo> ContentInfos {
			get { yield return new ToolWindowContentInfo(McpToolWindowContent.THE_GUID, McpToolWindowContent.DEFAULT_LOCATION, 0, false); }
		}

		public ToolWindowContent? GetOrCreate(Guid guid) {
			if (guid == McpToolWindowContent.THE_GUID)
				return content ??= new McpToolWindowContent(documentTabService, decompilerService, commands);
			return null;
		}
	}

	sealed class McpToolWindowContent : ToolWindowContent {
		public static readonly Guid THE_GUID = new Guid("A1B2C3D4-E5F6-7890-ABCD-EF0123456789");
		public const AppToolWindowLocation DEFAULT_LOCATION = AppToolWindowLocation.DefaultHorizontal;

		public override Guid Guid => THE_GUID;
		public override string Title => "MCP Server";
		public override object? UIObject => panel;
		public override IInputElement? FocusedElement => panel;
		public override FrameworkElement? ZoomElement => panel;

		readonly McpPanel panel;
		readonly McpViewModel viewModel;

		public McpToolWindowContent(IDocumentTabService documentTabService, IDecompilerService decompilerService, [ImportMany] IEnumerable<Lazy<IMenuItem>> commands) {
			var toolHandler = new McpToolHandler(documentTabService, decompilerService) { Commands = commands };
			viewModel = new McpViewModel(toolHandler);
			panel = new McpPanel { DataContext = viewModel };
            // The cached tool window owns a session for the lifetime of dnSpy.
            Application.Current.Exit += (_, __) => viewModel.Dispose();
		}

		public override void OnVisibilityChanged(ToolWindowContentVisibilityEvent visEvent) {
			// Hiding or removing the dock only detaches the view.
		}
	}
}
