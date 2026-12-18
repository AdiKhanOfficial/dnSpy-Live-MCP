using System.Collections.Generic;
using dnSpy.Contracts.Extension;

namespace dnSpy.Extension.MCP {
	[ExportExtension]
	sealed class TheExtension : IExtension {
		public IEnumerable<string> MergedResourceDictionaries {
			get { yield break; }
		}

		public ExtensionInfo ExtensionInfo => new ExtensionInfo {
			ShortDescription = "MCP Server - AI-powered .NET assembly analysis via Model Context Protocol",
		};

		public void OnEvent(ExtensionEvent @event, object? obj) { }
	}
}
