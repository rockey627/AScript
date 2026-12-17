using AScript;
using AScript.Generation.TokenHandlers;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace AScriptToolkit
{
	[CodeGeneratorRegistration(typeof(A3FileGenerator), nameof(A3FileGenerator), "{FAE04EC1-301F-11D3-BF4B-00C04F79EFBC}")]
	public class A3FileGenerator : IVsSingleFileGenerator
	{
		private string _extension;

		public int DefaultExtension(out string pbstrDefaultExtension)
		{
			pbstrDefaultExtension = _extension ?? ".txt";
			return 0;
		}

		public int Generate(string wszInputFilePath, string bstrInputFileContents, string wszDefaultNamespace, IntPtr[] rgbOutputFileContents, out uint pcbOutput, IVsGeneratorProgress pGenerateProgress)
		{
			string result;
			var parameters = new Dictionary<string, object>();
			try
			{
				var usings = new HashSet<string>();
				var template = new Template(bstrInputFileContents);
				template.Options.BaseDirectory = Path.GetDirectoryName(wszInputFilePath);
				template.Context.AddTokenHandler("using", new GenerateUsingTokenHandler(usings));
				template.Context.AddTokenHandler("context", new GenerateContextTokenHandler(null));
				template.Context.AddTokenHandler("parameter", new GenerateParameterTokenHandler(parameters));
				template.Context.GetTypeFunc = typeName =>
				{
					// 从wszInputFilePath文件所在项目及其引用程序集检索typeName类型
					return A3TypeResolver.Resolve(typeName, wszInputFilePath, usings);
				};
				// @context 只写了类型没有默认值时，先按类型补一个默认实例
				A3ContextDefaults.Apply(template.Context, bstrInputFileContents, wszInputFilePath, usings);
				result = template.Render(null);
			}
			catch (Exception ex)
			{
				result = ex.ToString();
			}
			if (parameters.TryGetValue("extension", out var extObj))
			{
				_extension = ((string)extObj)?.Trim().Trim('"', '\'');
			}
			var codeBuffer = Encoding.UTF8.GetBytes(result);
			rgbOutputFileContents[0] = Marshal.AllocCoTaskMem(codeBuffer.Length);
			Marshal.Copy(codeBuffer, 0, rgbOutputFileContents[0], codeBuffer.Length);
			pcbOutput = (uint)codeBuffer.Length;
			return 0;
		}
	}
}
