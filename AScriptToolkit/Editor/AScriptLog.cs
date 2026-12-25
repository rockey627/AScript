using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// <para>扩展的诊断日志</para>
	/// <para>写入 %TEMP%\AScriptToolkit.log，用于确认着色器、补全等部件是否被编辑器加载</para>
	/// <para>默认关闭：设置环境变量 ASCRIPTTOOLKIT_LOG=1 之后启动 VS 即可打开日志，</para>
	/// <para>不需要重新编译（排查「装的是哪个版本」「补全列表里有什么」等问题时很有用）</para>
	/// </summary>
	internal static class AScriptLog
	{
		/// <summary>
		/// 是否输出日志（设置环境变量 ASCRIPTTOOLKIT_LOG=1 之后打开）
		/// </summary>
		public static bool Enabled
		{
			get
			{
#if DEBUG
				try
				{
					string value = Environment.GetEnvironmentVariable("ASCRIPTTOOLKIT_LOG");
					return !string.IsNullOrEmpty(value) && value != "0";
				}
				catch (Exception)
				{
					return false;
				}
#else
				return false;
#endif
			}
		}

		private static readonly object _sync = new object();
		private static int _failureCount;

		/// <summary>
		/// <para>记录当前运行的扩展版本</para>
		/// <para>用来确认 VS 中运行的是不是刚编译出来的版本</para>
		/// </summary>
		public static void WriteVersion()
		{
			if (!Enabled) return;
			try
			{
				Assembly assembly = typeof(AScriptLog).Assembly;
				string location = assembly.Location;
				string time = string.Empty;
				try
				{
					if (!string.IsNullOrEmpty(location) && File.Exists(location))
					{
						time = File.GetLastWriteTime(location)
							.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
					}
				}
				catch (Exception)
				{
					// 忽略
				}
				Write("扩展已加载：" + assembly.GetName().FullName + " 位置：" + location + " 编译时间：" + time);
			}
			catch (Exception ex)
			{
				Write("记录扩展版本失败：" + ex.Message);
			}
		}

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
