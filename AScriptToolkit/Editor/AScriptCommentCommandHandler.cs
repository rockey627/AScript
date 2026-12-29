using System.ComponentModel.Composition;
using Microsoft.VisualStudio.Commanding;
using Microsoft.VisualStudio.Text.Editor.Commanding;
using Microsoft.VisualStudio.Text.Editor.Commanding.Commands;
using Microsoft.VisualStudio.Utilities;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// <para>接管 VS 自带的「注释选定内容」与「取消注释选定内容」命令</para>
	/// <para>Ctrl+K Ctrl+C 与 Ctrl+K Ctrl+U 都是 VS 自带的命令，这里只替换它们在 AScript 文件中的
	/// 处理方式，不注册任何新的快捷键；折叠、展开同样直接使用 VS 自带的命令</para>
	/// </summary>
	[Name("AScriptCommentCommandHandler")]
	[ContentType(AScriptContentTypes.Template)]
	[ContentType(AScriptContentTypes.Script)]
	[Export(typeof(ICommandHandler))]
	internal sealed class AScriptCommentCommandHandler :
		ICommandHandler<CommentSelectionCommandArgs>,
		ICommandHandler<UncommentSelectionCommandArgs>
	{
		/// <summary>
		/// 命令的显示名称
		/// </summary>
		public string DisplayName
		{
			get { return "AScript 注释"; }
		}

		/// <summary>
		/// 注释命令始终可用
		/// </summary>
		public CommandState GetCommandState(CommentSelectionCommandArgs args)
		{
			return CommandState.Available;
		}

		/// <summary>
		/// 按模板的规则注释选中的文本
		/// </summary>
		public bool ExecuteCommand(CommentSelectionCommandArgs args, CommandExecutionContext executionContext)
		{
			return AScriptCommandHandler.ApplyComment(args.TextView, args.SubjectBuffer, true);
		}

		/// <summary>
		/// 取消注释命令始终可用
		/// </summary>
		public CommandState GetCommandState(UncommentSelectionCommandArgs args)
		{
			return CommandState.Available;
		}

		/// <summary>
		/// 按模板的规则取消选中文本的注释
		/// </summary>
		public bool ExecuteCommand(UncommentSelectionCommandArgs args, CommandExecutionContext executionContext)
		{
			return AScriptCommandHandler.ApplyComment(args.TextView, args.SubjectBuffer, false);
		}
	}
}
