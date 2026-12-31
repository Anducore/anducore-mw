# API de plugins — MediaWorks

Plugins são assemblies .NET carregados na inicialização do app, de:

- `<DataDir>/plugins/**.dll` — `%LOCALAPPDATA%\MediaWorks\plugins` (ou `<exe>\Data\plugins` no modo portátil)
- `<pasta do app>/plugins/**.dll`

Cada DLL sobe num `AssemblyLoadContext` próprio: dependências na mesma pasta do
plugin resolvem localmente; assemblies `MediaWorks.*` vêm do processo host
(compartilhando os mesmos tipos). **Referencie `MediaWorks.Core` com
`PrivateAssets="all"`/`CopyLocal` desligado** — não distribua o Core junto.

## Ponto de entrada

```csharp
public class MeuPlugin : IMediaWorksPlugin
{
    public string Id      => "minhaempresa.mw.exemplo";
    public string Name    => "Meu Plugin";
    public string Version => "1.0.0";

    public void Initialize(IPluginHost host)
    {
        host.RegisterThumbnailRenderer(new MeuRenderer());
        host.RegisterBatchStep(new MeuPasso());
        host.Log("pronto");           // → <DataDir>/logs/plugins.log
        // host.PluginDataDir         // pasta privada de dados do plugin
    }
}
```

## Pontos de extensão (v1)

| Interface | O que faz |
|---|---|
| `IPluginThumbnailRenderer` | `CanHandle(ext, kind)` + `RenderAsync(stream, maxSide)` → bytes de imagem (png/jpg/webp). Consultado **antes** dos decoders nativos — pode cobrir formatos novos ou melhorar thumbs de formatos conhecidos. |
| `IPluginBatchStep` | `Op` (nome usado em batch sets) + `ExecuteAsync(ctx, argA, argB)`. O `ctx` expõe `File` (entidade do catálogo), `Storage` (provider do volume — funciona com remoto), `AbsolutePath`, `OpenRead/WriteAsync`. Nomes das ops nativas (`rotate`, `filter`, `rename`…) são reservados. |

Retornar `false` em `ExecuteAsync` é falha suave: os passos seguintes do mesmo
arquivo continuam. Lançar exceção aborta só aquele arquivo (vai para o log do batch).

## Exemplo mínimo

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include="MediaWorks.Core.dll" Private="false" />
  </ItemGroup>
</Project>
```

Compile, copie a DLL para `%LOCALAPPDATA%\MediaWorks\plugins\` e reinicie o app.
Um plugin de exemplo funcional está em `tests/MediaWorks.TestPlugin`.

## Fora de escopo na v1

Providers de storage e de IA customizados, hooks de UI e eventos — previstos
para versões futuras da API (o roadmap está em `PROJETO.md`).
