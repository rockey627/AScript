using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// 配对括号高亮的相关常量
	/// </summary>
	internal static class AScriptBraceMatching
	{
		/// <summary>
		/// <para>分类类型的名称</para>
		/// <para>分类类型与颜色格式用同一个名称，编辑器才能把它们对应起来</para>
		/// </summary>
		public const string ClassificationTypeName = "AScriptBraceMatch";

		/// <summary>
		/// <para>编辑器内置的「括号配对第一层」分类类型名称</para>
		/// <para>使用内置的分类类型，配对括号的颜色与 C# 等语言中的效果一致，</para>
		/// <para>用户可以在「工具 &gt; 选项 &gt; 文本编辑器」中统一调整</para>
		/// </summary>
		public const string BuiltInClassificationTypeName = "brace pair level one";
	}

	/// <summary>
	/// <para>配对括号的分类类型注册</para>
	/// <para>ClassificationTypeDefinition 是密封类，只能导出静态字段</para>
	/// </summary>
	internal static class AScriptBraceMatchClassificationDefinitions
	{
#pragma warning disable 649 // 导出的静态字段由 MEF 赋值
		/// <summary>
		/// 把配对括号的分类类型注册到编辑器
		/// </summary>
		[Export]
		[Name(AScriptBraceMatching.ClassificationTypeName)]
		internal static ClassificationTypeDefinition BraceMatchClassificationType;
#pragma warning restore 649
	}

	/// <summary>
	/// <para>配对括号的高亮格式</para>
	/// <para>光标位于括号上时，与之配对的括号用此格式高亮显示</para>
	/// </summary>
	[Export(typeof(EditorFormatDefinition))]
	[Name(AScriptBraceMatching.ClassificationTypeName)]
	[ClassificationType(ClassificationTypeNames = AScriptBraceMatching.ClassificationTypeName)]
	[UserVisible(true)]
	internal sealed class AScriptBraceMatchFormat : EditorFormatDefinition
	{
		public AScriptBraceMatchFormat()
		{
			this.DisplayName = "AScript 配对括号";
			// 只设置背景色，括号的字形颜色保持正常，便于看清配对的括号
			this.BackgroundColor = Color.FromArgb(0x60, 0x80, 0xC0, 0xFF);
		}
	}

	/// <summary>
	/// <para>配对括号的状态</para>
	/// <para>同一个缓冲区只保留一份状态，视图与分类器共用</para>
	/// </summary>
	internal sealed class AScriptBraceMatchState
	{
		private readonly ITextBuffer _buffer;
		private readonly List<AScriptClassifier> _classifiers = new List<AScriptClassifier>();
		private int _caretPosition = -1;

		public AScriptBraceMatchState(ITextBuffer buffer)
		{
			this._buffer = buffer;
		}

		/// <summary>缓冲区</summary>
		public ITextBuffer Buffer
		{
			get { return this._buffer; }
		}

		/// <summary>
		/// <para>光标位置</para>
		/// <para>位置变化时配对的括号也会变化，此时通知分类器重新着色</para>
		/// </summary>
		public int CaretPosition
		{
			get { return this._caretPosition; }
			set
			{
				if (this._caretPosition == value) return;
				this._caretPosition = value;

				this.RaiseClassificationChanged();
			}
		}

		/// <summary>
		/// <para>更新光标位置并强制重新着色</para>
		/// <para>文本变化时光标位置可能不变，但配对的括号已经改变，因此需要强制通知</para>
		/// </summary>
		public void Refresh(int caretPosition)
		{
			this._caretPosition = caretPosition;

			this.RaiseClassificationChanged();
		}

		/// <summary>
		/// 登记分类器（分类器是编辑器按需创建的，可能晚于视图）
		/// </summary>
		public void Attach(AScriptClassifier classifier)
		{
			if (classifier == null) return;
			lock (this._classifiers)
			{
				if (!this._classifiers.Contains(classifier)) this._classifiers.Add(classifier);
			}
		}

		/// <summary>
		/// 通知所有登记的分类器重新着色
		/// </summary>
		private void RaiseClassificationChanged()
		{
			AScriptClassifier[] classifiers;
			lock (this._classifiers)
			{
				if (this._classifiers.Count == 0) return;
				classifiers = this._classifiers.ToArray();
			}

			foreach (AScriptClassifier classifier in classifiers)
			{
				try
				{
					classifier.RaiseClassificationChanged();
				}
				catch (Exception ex)
				{
					AScriptLog.Write("通知重新着色失败：" + ex.Message);
				}
			}
		}
	}

	/// <summary>
	/// 缓冲区与配对括号状态的对应关系
	/// </summary>
	internal static class AScriptBraceMatchStates
	{
		private static readonly ConditionalWeakTable<ITextBuffer, AScriptBraceMatchState> _states =
			new ConditionalWeakTable<ITextBuffer, AScriptBraceMatchState>();

		public static AScriptBraceMatchState GetOrCreate(ITextBuffer buffer)
		{
			return _states.GetValue(buffer, b => new AScriptBraceMatchState(b));
		}
	}

	/// <summary>
	/// <para>跟踪光标位置的变化，重新计算配对的括号</para>
	/// </summary>
	[Export(typeof(IWpfTextViewCreationListener))]
	[ContentType(AScriptContentTypes.Template)]
	[TextViewRole(PredefinedTextViewRoles.Document)]
	[Name("AScriptBraceMatchListener")]
	internal sealed class AScriptBraceMatchViewListener : IWpfTextViewCreationListener
	{
		public void TextViewCreated(IWpfTextView textView)
		{
			if (textView == null || textView.TextBuffer == null) return;

			AScriptBraceMatchState state = AScriptBraceMatchStates.GetOrCreate(textView.TextBuffer);
			state.Refresh(GetCaretPosition(textView));
			AScriptLog.Write("配对括号：视图已创建，光标 " + GetCaretPosition(textView));

			textView.Caret.PositionChanged += (sender, args) =>
			{
				int position = GetCaretPosition(textView);
				state.Refresh(position);
				AScriptLog.Write("配对括号：光标移动到 " + position);
			};
			// 文本变化后光标位置与配对的括号都可能改变
			textView.TextBuffer.Changed += (sender, args) =>
			{
				state.Refresh(GetCaretPosition(textView));
			};
		}

		private static int GetCaretPosition(IWpfTextView textView)
		{
			try
			{
				if (textView.Caret == null || textView.Caret.Position == null) return -1;
				return textView.Caret.Position.BufferPosition.Position;
			}
			catch (Exception)
			{
				return -1;
			}
		}
	}

	/// <summary>
	/// <para>脚本文件（.as）中跟踪光标位置的变化，重新计算配对的括号</para>
	/// <para>行为与模板中的脚本块一致</para>
	/// </summary>
	[Export(typeof(IWpfTextViewCreationListener))]
	[ContentType(AScriptContentTypes.Script)]
	[TextViewRole(PredefinedTextViewRoles.Document)]
	[Name("AScriptScriptBraceMatchListener")]
	internal sealed class AScriptScriptBraceMatchViewListener : IWpfTextViewCreationListener
	{
		public void TextViewCreated(IWpfTextView textView)
		{
			if (textView == null || textView.TextBuffer == null) return;

			AScriptBraceMatchState state = AScriptBraceMatchStates.GetOrCreate(textView.TextBuffer);
			state.Refresh(GetCaretPosition(textView));

			textView.Caret.PositionChanged += (sender, args) =>
			{
				state.Refresh(GetCaretPosition(textView));
			};
			// 文本变化后光标位置与配对的括号都可能改变
			textView.TextBuffer.Changed += (sender, args) =>
			{
				state.Refresh(GetCaretPosition(textView));
			};
		}

		private static int GetCaretPosition(IWpfTextView textView)
		{
			try
			{
				if (textView.Caret == null || textView.Caret.Position == null) return -1;
				return textView.Caret.Position.BufferPosition.Position;
			}
			catch (Exception)
			{
				return -1;
			}
		}
	}
}
