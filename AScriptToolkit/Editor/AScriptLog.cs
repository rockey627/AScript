using System;
using System.Globalization;
using System.IO;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// <para>扩展的诊断日志</para>
	/// <para>写入 %TEMP%\AScriptToolkit.log，用于确认着色器、补全等部件是否被编辑器加载</para>
	/// </summary>
	internal static class AScriptLog
	{
		private static readonly object _sync = new object();
		private static bool _enabled = true;

		public static void Write(string message)
		{
			if (!_enabled) return;
			try
			{
				lock (_sync)
				{
					string path = Path.Combine(Path.GetTempPath(), "AScriptToolkit.log");
					File.AppendAllText(path,
						DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + message + Environment.NewLine);
				}
			}
			catch (Exception)
			{
				// 日志失败不影响功能
				_enabled = false;
			}
		}
	}
}
