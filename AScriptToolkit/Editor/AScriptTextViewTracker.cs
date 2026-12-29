using System.ComponentModel.Composition;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Outlining;
using Microsoft.VisualStudio.Utilities;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// <para>跟踪当前获得焦点的 AScript 文本视图</para>
	/// <para>命令执行时需要知道当前正在编辑的是哪个视图，
	/// 这里通过视图的焦点事件记录下来，同时把编辑器的折叠管理器保存下来供命令使用</para>
	/// </summary>
	[Export(typeof(ITextViewCreationListener))]
	[ContentType(AScriptContentTypes.Template)]
	[ContentType(AScriptContentTypes.Script)]
	[TextViewRole(PredefinedTextViewRoles.Document)]
	internal sealed class AScriptTextViewTracker : ITextViewCreationListener
	{
		private static ITextView _focusedView;
		private static IOutliningManagerService _outliningManagerService;

		/// <summary>
		/// 当前获得焦点的 AScript 视图，没有焦点时为 null
		/// </summary>
		public static ITextView FocusedView
		{
			get { return _focusedView; }
		}

		/// <summary>
		/// 编辑器的折叠管理器服务
		/// </summary>
		public static IOutliningManagerService OutliningManagerService
		{
			get { return _outliningManagerService; }
		}

		/// <summary>
		/// 折叠管理器服务由 MEF 注入
		/// </summary>
		[Import]
		private IOutliningManagerService OutliningManagerServiceImport
		{
			get { return _outliningManagerService; }
			set { _outliningManagerService = value; }
		}

		public void TextViewCreated(ITextView textView)
		{
			if (textView == null) return;
			textView.GotAggregateFocus += (sender, args) => _focusedView = textView;
			textView.LostAggregateFocus += (sender, args) =>
			{
				if (object.ReferenceEquals(_focusedView, textView)) _focusedView = null;
			};
		}
	}
}
