del /q *.nupkg
dotnet pack ../AScript/AScript.csproj -c Release -o .
dotnet pack ../AScript.Lang.Go/AScript.Lang.Go.csproj -c Release -o .
dotnet pack ../AScript.Lang.JavaScript/AScript.Lang.JavaScript.csproj -c Release -o .
dotnet pack ../AScript.Lang.JavaScript.axios/AScript.Lang.JavaScript.axios.csproj -c Release -o .
dotnet pack ../AScript.Lang.JavaScript.fs/AScript.Lang.JavaScript.fs.csproj -c Release -o .
dotnet pack ../AScript.Lang.Lua/AScript.Lang.Lua.csproj -c Release -o .
dotnet pack ../AScript.Lang.Lua.io/AScript.Lang.Lua.io.csproj -c Release -o .
dotnet pack ../AScript.Lang.Python3/AScript.Lang.Python3.csproj -c Release -o .
dotnet pack ../AScript.Lang.Sql/AScript.Lang.Sql.csproj -c Release -o .
dotnet pack ../AScript.Generation/AScript.Generation.csproj -c Release -o .
dotnet nuget push *.nupkg --skip-duplicate --source https://api.nuget.org/v3/index.json
pause