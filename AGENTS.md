# MediaWorks — Contexto do Projeto

## O que é

**MediaWorks (MW)** é um gerenciador/catalogador de mídia baseado em banco de dados de thumbnails,
desenvolvido pela marca **Anducore**. É um sucessor espiritual do **ThumbsPlus** (Cerious Software),
software abandonado sem atualizações há vários anos.

- **Licença/preço:** gratuito.
- **Plataforma alvo:** Windows 11 (desktop, 64-bit). Interface moderna nativa, mas **não** uma cópia
  visual do ThumbsPlus — layout redesenhado.
- **Objetivo:** cobrir todas as capacidades do ThumbsPlus + formatos modernos + recursos novos
  que o original nunca teve.

## Documentos do projeto

| Arquivo | Conteúdo |
|---|---|
| `AGENTS.md` | Este arquivo — contexto persistente para sessões futuras. |
| `PROJETO.md` | Detalhamento completo: análise do ThumbsPlus, arquitetura, layout, roadmap por fases. |

Ler `PROJETO.md` antes de qualquer tarefa de implementação para entender o escopo e a fase atual.

## Decisões técnicas (propostas — confirmar com o dono antes de codificar)

- **Stack (decidida pelo dono):** C# / .NET 8+ com **WPF + WPF UI** (biblioteca Fluent;
  Mica, temas claro/escuro). WinUI 3 descartado — WPF escolhido pela versatilidade.
- **Banco de dados:** provider **escolhido pelo usuário** por catálogo, apenas engines
  client/server com concorrência real: SQL Server, PostgreSQL, Oracle, MySQL/MariaDB —
  via **EF Core multi-provider**. **SQLite é suportado apenas como opção
  single-instance** (usuário doméstico sem servidor, modo portátil) — um lockfile
  `.mwlock` impede segunda instância; não usar SQLite para catálogo compartilhado.
  Padrão local embutido: **SQL Server LocalDB**. Suporta **múltiplas instâncias
  concorrentes** (mesmo PC ou rede) com versionamento otimista nos providers
  client/server.
- **Storage:** camada **VFS plugável** — local + nuvem (OneDrive, Google Drive,
  SharePoint, FTP, SFTP, WebDAV, S3) como volumes do catálogo.
- **Decodificação de imagem:** **SkiaSharp** (decisão — ImageSharp 4.x exige licença
  paga) + WIC quando útil; **LibRaw** para RAW de câmeras; **FFmpeg** para vídeo;
  renderizador 3D para OBJ/STL/FBX/glTF/3MF/PLY.
- **IA:** estritamente **opcional (opt-in, desligada por padrão)** — provedores
  plugáveis (ONNX local ou APIs externas) para auto-tag, busca por conteúdo,
  faces, filtros visuais e detecção NSFW.
- **Distribuição:** repositório no GitHub (conta `Anducore`) + artefatos em
  GitHub Releases. **Auto-update implementado desde o início** (Velopack +
  Releases, canais stable/beta) para beta testers receberem correções sem reinstalar.
- **Idiomas da UI:** português (pt-BR) e inglês, via arquivos de recurso.
- **Distribuição:** MSIX / instalador, com modo portátil previsto.

## Convenções

- Idioma da comunicação e da documentação: **português (pt-BR)**.
- Código, identificadores e comentários técnicos: **inglês**.
- Marca: "MediaWorks", produto "Anducore". Não usar o nome/ícone do ThumbsPlus em nenhum lugar.
- Nunca copiar assets, código ou strings do ThumbsPlus — apenas paridade de *funcionalidades*.

## Estrutura do código

```
MediaWorks.sln
src/
  MediaWorks.Core/      entidades, enums, IStorageProvider (VFS), TaskItem/ITaskQueue
  MediaWorks.Data/      CatalogContext EF Core multi-provider + concorrência otimista
                        (rowversion SqlServer / xmin Npgsql)
  MediaWorks.Storage/   providers VFS (LocalStorageProvider)
  MediaWorks.Services/  TaskQueue, ScanService, ThumbnailService (SkiaSharp + aHash),
                        ThumbsPlusImportService (JetDatabaseReader — .tpdb8 JET 4.0),
                        Ai/ (OnnxAiProvider CLIP + ClipTokenizer BPE, ExternalApiAiProvider
                        OpenAI-compat, AiBatchService, ProtectedSecrets DPAPI),
                        UpdateService (GitHub Releases), CatalogService (settings)
  MediaWorks.App/       WPF + WPF-UI: shell (menu, toolbar, árvore, grid, detalhes,
                        status, janela de tarefas), dialogs, MVVM próprio
tests/MediaWorks.Tests/ xUnit + EF InMemory
docs/                   mockup.html + mediaworks-mockup.png
.github/workflows/      ci.yml (build+test) · release.yml (tag v* → zip em GitHub Releases)
```

## Comandos

```powershell
dotnet build MediaWorks.sln
dotnet test MediaWorks.sln
dotnet run --project src/MediaWorks.App
```

## Estado atual

Funcionalmente completo até a Fase 8 parcial: catálogo completo, volumes remotos
FTP/SFTP, mapa GPS, mapa de providers SQL Server/PostgreSQL/Oracle/MySQL,
importador ThumbsPlus (.tpdb8 validado E2E com 178k arquivos), release
v0.1.0-beta publicada com auto-update Velopack. Repo: `Anducore/anducore-mw`.
Ver roadmap em `PROJETO.md`.

**Ambiente:** LocalDB v16 instalado (`(localdb)\MSSQLLocalDB`), catálogo padrão
`MediaWorks`. Repo em `C:\dev\Anducore\MW`. WSL disponível para testar
PostgreSQL/MySQL/Oracle. Testes unitários não dependem de banco (EF InMemory).
