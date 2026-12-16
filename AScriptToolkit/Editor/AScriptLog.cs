using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// <para>扩展的诊断日志</para>
	/// <para>写入 %TEMP%\AScriptToolkit.log，用于确认着色器、补全等部件是否被编辑器加载</para>
	/// <para>功能正常后可以关闭日志：把 Enabled 改为 false 即可（默认关闭）</para>
	/// </summary>
	internal static class AScriptLog
	{
		/// <summary>
		/// 是否输出日志（排查问题时改为 true 重新编译即可）
		/// </summary>
		public const bool Enabled = false;

		private static readonly object _sync = new object();
		private static int _failureCount;

		public static void Write(string message)
		{
			if (!Enabled) return;
			try
			{
				lock (_sync)
				{
					string path = Path.Combine(Path.GetTempPath(), "AScriptToolkit.log");
					string line = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)
						+ " " + message + Environment.NewLine;
					// 允许其他程序同时读取日志文件，避免因为文件被占用而写不进去
					using (var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
					using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
					{
						writer.Write(line);
					}
					_failureCount = 0;
				}
			}
			catch (Exception ex)
			{
				// 日志失败不影响功能，连续失败多次之后不再尝试
				if (++_failureCount > 10) return;
				try
				{
					string path = Path.Combine(Path.GetTempPath(), "AScriptToolkit.log");
					File.AppendAllText(path, "日志写入失败：" + ex.Message + Environment.NewLine);
				}
				catch (Exception)
				{
					// 忽略
				}
			}
		}
	}
}
