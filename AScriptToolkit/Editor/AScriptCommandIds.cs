using System;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// <para>AScript 扩展提供的命令</para>
	/// <para>命令的定义在 AScriptToolkit.vsct 中，这里是与命令表对应的编号</para>
	/// </summary>
	internal static class AScriptCommandIds
	{
		/// <summary>
		/// 命令集的 GUID
		/// </summary>
		public static readonly Guid CommandSet = new Guid("{9F2C4A8E-6B31-4E7A-9C55-2D8E1F3B7A64}");

		/// <summary>
		/// 折叠所有可折叠项
		/// </summary>
		public const uint FoldAll = 0x0100;
		/// <summary>
		/// 展开所有已折叠的项
		/// </summary>
		public const uint UnfoldAll = 0x0101;
		/// <summary>
		/// 注释选中的文本
		/// </summary>
		public const uint Comment = 0x0102;
		/// <summary>
		/// 取消注释
		/// </summary>
		public const uint Uncomment = 0x0103;
	}

	/// <summary>
	/// 命令执行的结果
	/// </summary>
	internal static class CommandResult
	{
		/// <summary>
		/// 执行成功
		/// </summary>
		public const int Succeeded = 0;
		/// <summary>
		/// 执行失败
		/// </summary>
		public const int Failed = unchecked((int)0x80004005);
	}
}
