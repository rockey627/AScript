using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using AScript;
using AScript.Exceptions;
using AScript.Generation;
using AScript.Generation.TokenHandlers;
using AScript.Nodes;
using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace AScriptToolkit
{
	[CodeGeneratorRegistration(typeof(A3FileGenerator), nameof(A3FileGenerator), "{FAE04EC1-301F-11D3-BF4B-00C04F79EFBC}")]
	public class A3FileGenerator : IVsSingleFileGenerator
	{
		private string _extension;

		static A3FileGenerator()
		{
			Script.Langs.Set("js", AScript.Lang.JavaScript.JavaScriptLang.Instance);
			Script.Langs.Set("lua", AScript.Lang.Lua.LuaLang.Instance);
			Script.Langs.Set("go", AScript.Lang.Go.GoLang.Instance);
		}

		public int DefaultExtension(out string pbstrDefaultExtension)
		{
			pbstrDefaultExtension = _extension ?? ".txt";
			return 0;
		}

		public int Generate(string wszInputFilePath, string bstrInputFileContents, string wszDefaultNamespace, IntPtr[] rgbOutputFileContents, out uint pcbOutput, IVsGeneratorProgress pGenerateProgress)
		{
			try
			{
				var parameters = new Dictionary<string, GenerateVariable>();
				var usings = new HashSet<string>(TemplateUsingResolver.DefaultNamespaces, StringComparer.Ordinal);
				var template = new Template(bstrInputFileContents);
				template.Options.BaseDirectory = Path.GetDirectoryName(wszInputFilePath);
				template.Context.AddTokenHandler("using", new GenerateUsingTokenHandler(usings));
				template.Context.AddTokenHandler("context", new GenerateContextTokenHandler(null));
				template.Context.AddTokenHandler("parameter", new GenerateParameterTokenHandler(parameters));
				template.Context.GetTypeFunc = typeName =>
				{
					// 只检索已 using 命名空间内的类型，不用检索项目
					return NamespaceTypeResolver.Resolve(typeName, usings);
				};
				var result = template.Render(null);
				if (parameters.TryGetValue("extension", out var extObj))
				{
					_extension = GetExtension(extObj.Value);
				}
				WriteOutput(result, rgbOutputFileContents, out pcbOutput);
				return 0;
			}
			catch (ScriptException ex)
			{
				pcbOutput = 0;
				// 生成失败：返回错误码，VS 会把这次生成标记为失败
				if (pGenerateProgress == null || ex.Token.Line < 1 && ex.Token.Column < 1)
				{
					return Marshal.GetHRForException(ex);
				}
				WriteOutput(ex.Message, rgbOutputFileContents, out pcbOutput);
				int line = ex.Token.Line;
				int column = ex.Token.Column;
				if (line < 1) line = 1;
				if (column < 1) column = 1;
				pGenerateProgress.GeneratorError(0, 0, ex.Message, (uint)line, (uint)column);
				return 0;
			}
			catch (Exception ex)
			{
				// 生成失败：返回错误码，VS 会把这次生成标记为失败
				pcbOutput = 0;
				return Marshal.GetHRForException(ex);
			}
		}

		/// <summary>
		/// <para>把内容写入生成器的输出</para>
		/// <para>生成失败时也要输出内容，否则 VS 会提示「未能对输入文件产生输出」</para>
		/// </summary>
		private static void WriteOutput(string content, IntPtr[] rgbOutputFileContents, out uint pcbOutput)
		{
			byte[] buffer = Encoding.UTF8.GetBytes(content ?? string.Empty);
			rgbOutputFileContents[0] = Marshal.AllocCoTaskMem(buffer.Length);
			Marshal.Copy(buffer, 0, rgbOutputFileContents[0], buffer.Length);
			pcbOutput = (uint)buffer.Length;
		}

		private static string GetExtension(object extObj)
		{
			if (extObj is string s)
			{
				return s.Trim().Trim('"', '\'');
			}
			if (extObj is TreeBuilder builder)
			{
				return GetExtension(builder.Root);
			}
			if (extObj is ObjectNode objectNode)
			{
				return GetExtension(objectNode.Data);
			}
			return null;
		}
	}
}
