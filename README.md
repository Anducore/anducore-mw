# MediaWorks

Gerenciador/catalogador de mídia gratuito baseado em banco de dados de thumbnails
para Windows 11 — sucessor espiritual do ThumbsPlus. Produto **Anducore**.

- **Documentação do projeto:** [PROJETO.md](PROJETO.md) — escopo completo, stack,
  layout e roadmap por fases.
- **Downloads:** veja [Releases](../../releases).
- **Auto-update:** o app detecta novas versões no GitHub Releases e se atualiza
  automaticamente (desde as builds beta).

## Stack

C# / .NET 8 · WPF + WPF UI (Fluent) · EF Core multi-provider
(SQL Server/LocalDB, PostgreSQL, Oracle, MySQL/MariaDB) · Velopack + GitHub Releases.

## Recursos (beta atual)

- Catálogo em banco escolhido pelo usuário (LocalDB incluso de fábrica;
  SQL Server, PostgreSQL, MySQL/MariaDB e Oracle via string de conexão)
- Digitalização de pastas locais **e remotas (FTP/SFTP)** com fila de
  tarefas em background, progresso e ETA
- Thumbnails (imagens, RAW/HEIC via codec do Windows, vídeo/PDF via shell,
  fontes, modelos 3D STL/OBJ com renderizador próprio, ZIP navegável)
- Organização: rating 0-5, color labels, flags, keywords, anotações,
  campos de usuário, galerias manuais e **inteligentes** (por regra)
- Busca: texto, critérios avançados, imagens similares (pHash),
  cor dominante, duplicatas, buscas salvas
- Edição em lote: rotacionar, converter formato, redimensionar,
  renomear (padrão `*`/`#`), marca d'água — tudo na fila de tarefas
- Viewer com zoom/pan, slideshow, folha de contato, impressão,
  galeria web exportável, papel de parede
- Mapa GPS (WebView2 + OpenStreetMap), timeline, XMP sidecar (opt-in),
  captura de tela/scanner direto para o catálogo
- Multi-instância com heartbeat de sessão; catálogo exportável em JSON
- **Auto-update** via Velopack + GitHub Releases (canais stable/beta)

## Como rodar a partir do código

```powershell
dotnet restore MediaWorks.sln
dotnet run --project src/MediaWorks.App
dotnet test tests/MediaWorks.Tests
```

Pré-requisito: **SQL Server LocalDB** (`scripts/Install-LocalDB.ps1`
instala silenciosamente; rode como administrador).
