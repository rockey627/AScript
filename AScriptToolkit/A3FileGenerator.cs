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
				var codeBuffer = Encoding.UTF8.GetBytes(result);
				rgbOutputFileContents[0] = Marshal.AllocCoTaskMem(codeBuffer.Length);
				Marshal.Copy(codeBuffer, 0, rgbOutputFileContents[0], codeBuffer.Length);
				pcbOutput = (uint)codeBuffer.Length;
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
				int line = ex.Token.Line;
				int column = ex.Token.Column;
				if (line < 1) line = 1;
				if (column < 1) column = 1;
				pGenerateProgress.GeneratorError(0, 0, ex.Message, (uint)line, (uint)column);
				return Marshal.GetHRForException(ex);
			}
			catch (Exception ex)
			{
				// 生成失败：返回错误码，VS 会把这次生成标记为失败
				pcbOutput = 0;
				return Marshal.GetHRForException(ex);
			}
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
