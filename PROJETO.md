# MediaWorks — Especificação e Plano de Desenvolvimento

> Gerenciador de mídia baseado em banco de dados de thumbnails.
> Produto **Anducore** · Gratuito · Windows 11 · Sucessor do ThumbsPlus.

---

## 1. Análise do ThumbsPlus — capacidades a cobrir

Levantamento de tudo que o ThumbsPlus (v10 e anteriores) fazia, organizado por domínio.
Cada item vira requisito do MediaWorks.

### 1.1 Banco de dados e catalogação

- Banco de dados relacional central (ThumbsPlus usava Access JET `.tpdb8` e SQLite;
  Pro/Network suportavam SQL Server, MySQL, MariaDB, PostgreSQL, Sybase ASA).
- Thumbnails armazenados no banco ou em arquivos externos; suporte a milhões de itens.
- Métricas de imagem armazenadas junto ao thumbnail → busca por **similaridade visual**
  (cor/forma) e ordenação por semelhança.
- Catalogação de **mídia offline** (CDs, DVDs, HDs externos desconectados): o catálogo
  mantém thumbnails e metadados de volumes não montados; busca funciona offline e o
  software pede para conectar o volume ao abrir o arquivo.
- Tasks em background: geração/atualização de thumbnails, batch, impressão de catálogos
  rodam em segundo plano com fila de tarefas.
- Verificação/manutenção do banco: compactar, reparar, re-sincronizar com o disco,
  detectar arquivos movidos/renomeados/orfãos.
- Múltiplos bancos de dados (abrir/criar catálogos diferentes).

### 1.2 Navegação e gerenciamento de arquivos

- Árvore de pastas estilo Explorer: drives locais, rede, favoritos.
- Exibição de **arquivos ZIP como pastas** (navegação transparente).
- Operações de arquivo como o Explorer: copiar, mover, renomear (inclusive em lote),
  excluir, criar pastas, drag & drop entre pastas e para fora do app.
- "Found list": resultados de busca persistem como lista navegável.
- Abrir arquivo com editor externo configurável (lista de "editores externos").
- Ordenação flexível: nome, data, tamanho, dimensões, tipo, campos do banco.

### 1.3 Formatos suportados (mais de 100)

- Raster: JPEG, PNG, GIF (animado), BMP, TIFF (multi-página), PCX, TGA, PSD,
  JPEG 2000, WMF/EMF (metafiles/vetores), ICO, etc.
- RAW de câmera (edição Pro): CRW/CR2 (Canon), NEF (Nikon), ORF (Olympus),
  MRW/MDC (Minolta), DCR/DCS (Kodak), etc.
- Fontes: TTF/OTF renderizados como thumbnails; **instalar/remover fontes do Windows**
  a partir do app; visualizar character set.
- Vídeo e áudio: thumbnails e preview via DirectShow.
- Formatos científicos (Pro): Olympus Confocal TIFF, Biorad PIC, IPL.
- Plug-ins de formato: import filters do Photoshop (`.8bi`) e plug-ins OLE —
  arquitetura extensível de decodificadores.

### 1.4 Organização e metadados

- **Keywords** (palavras-chave) atribuídas a arquivos, com painel de gerenciamento.
- **Annotations** — texto longo associado a cada arquivo (legendas, notas).
- **Galleries** — coleções nomeadas de arquivos vindos de qualquer pasta
  (equivalente a "Collections" do Lightroom), com reordenação manual.
- **Campos definidos pelo usuário** (user-defined fields) no banco.
- Busca booleana combinando nome, keywords, anotações, campos, data, dimensões etc.

### 1.5 Visualização e edição

- Visualizador de imagem: zoom, pan, tela cheia, navegação sequencial, rotação de view.
- Edição: crop, resize, rotate (incluindo **rotação JPEG lossless**), ajustes de cor
  (brilho, contraste, gamma, HSL), níveis, filtros (sharpen, blur, emboss...).
- Informações do arquivo e EXIF/IPTC exibidos.

### 1.6 Batch processing ("sets")

- Conjuntos de processamento nomeados e reutilizáveis: sequência de passos
  (transformar → ajustar → carimbar texto/info do arquivo → converter formato → renomear).
- Escopo flexível: seleção, pasta atual, árvore inteira, padrão de nome.
- Batch set pode **chamar outro batch set** (composição).
- Saída: formato, pasta destino, esquema de renomeação com sequência numérica.
- Conversão simples `Image → Convert` para formatos comuns.

### 1.7 Saída e compartilhamento

- **Slideshow** com transições, looping, opções globais e por-show.
- **Impressão**: uma ou várias imagens por página, com/sem molduras e legendas;
  catálogos impressos de pasta/árvore com cabeçalho e rodapé.
- **Contact sheets** (folhas de contato) configuráveis.
- **Web pages**: wizard que gera galeria HTML com templates/temas, thumbs clicáveis
  para imagem full ou página de detalhe; preview em diferentes resoluções.
- Mudar **papel de parede** do Windows.

### 1.8 Aquisição e utilitários

- **Scanning TWAIN** (digitalizar direto para o catálogo).
- **Screen capture** automático (tela/janela) com auto-save.
- Utilitário de linha de comando (e DDE, legado).
- Customização extensa (13 abas de opções no original).

---

## 2. Stack técnica recomendada

| Camada | Escolha | Motivo |
|---|---|---|
| Linguagem/framework | C# · .NET 8+ | Ecossistema maduro de imagem/DB no Windows. |
| UI | **WPF + WPF UI** (biblioteca Fluent) — decidido | Visual Fluent/Win11 (Mica, temas) com a maturidade e versatilidade do WPF. |
| Banco | **Escolhido pelo usuário** por catálogo: SQL Server, PostgreSQL, Oracle, MySQL/MariaDB | Apenas engines client/server com concorrência real. Padrão local: SQL Server LocalDB (embutido, arquivo `.mdf`, zero configuração de servidor). |
| Acesso a dados | EF Core (multi-provider) | Mesmo código de domínio sobre qualquer banco; migrações por provider. |
| Concorrência | Multi-instância sobre o mesmo catálogo (mesmo PC ou rede) | Todos os providers suportados são multi-usuário/multi-instância por natureza; controle otimista via `rowversion`. |
| Storage de arquivos | **Camada VFS plugável**: local + nuvem (OneDrive, Google Drive, SharePoint, FTP, SFTP, WebDAV, S3...) | Navegar, catalogar e fazer thumbnails de volumes remotos como se fossem locais. SDKs: MS Graph (OneDrive/SharePoint), Google Drive API, FluentFTP, SSH.NET, SDKs S3. |
| Imagens raster | **SkiaSharp** (decisão — ImageSharp 4.x virou licença paga) + WIC quando útil | SkiaSharp: MIT, rápido, decodifica WebP/AVIF etc. WIC herda codecs do Windows (HEIC/AVIF se instalados). |
| RAW | LibRaw (wrapper .NET) | Cobertura ampla e atualizada de câmeras. |
| Vídeo | FFmpeg (via FFMpegCore) | Thumbnails e preview de praticamente qualquer container. |
| Vetores | SkiaSharp (SVG), WPF/Win2D para WMF/EMF | EMF/WMF legados + SVG moderno. |
| Metadados | MetadataExtractor / escrita XMP própria | EXIF, IPTC, XMP; sidecars `.xmp` para formatos sem embed. |
| Testes | xUnit + Testcontainers (SQL Server/PostgreSQL reais) ou EF Core InMemory | Testar no dialect real evita falsos positivos. |
| Distribuição/update | **Velopack** + GitHub Releases | Instalador **por usuário** (`%LocalAppData%`, sem admin) — o instalador oferecerá "somente eu" vs "todos os usuários"; delta updates, canais stable/beta — presente desde as builds de teste. |

**Decisão (dono do produto):** WPF + biblioteca Fluent (**WPF UI** / ModernWpf) —
maior maturidade e versatilidade para as muitas interfaces do projeto; Mica e temas
claro/escuro disponíveis na biblioteca. WinUI 3 descartado.

**Decisão (dono do produto):** engines client/server são os providers com
concorrência comprovada. **SQLite voltou como opção single-instance** — para o
usuário doméstico sem servidor e para o modo portátil (catálogo `.mwdb` ao lado
do exe). Um lockfile `.mwlock` junto ao banco bloqueia a abertura por uma segunda
instância; SQLite **não** deve ser usado para catálogo compartilhado/rede. Para
não exigir servidor instalado no uso doméstico, o padrão de fábrica é
**SQL Server LocalDB** (instância embutida por usuário, arquivo `.mdf`); em rede,
o usuário aponta para um servidor (SQL Server completo, PostgreSQL, Oracle ou
MySQL).

---

## 3. Layout recomendado para a interface

Visual Fluent/Windows 11, distinto do MDI antigo do ThumbsPlus:

```
┌──────────────────────────────────────────────────────────────────┐
│ Menu bar: Arquivo Editar Exibir Imagem Organizar Ferramentas Ajuda │
│ Toolbar: [btns de ícone c/ tooltip] · breadcrumb · busca global    │
├────────────┬───────────────────────────────────────┬─────────────┤
│ NAVIGATION │              THUMBNAIL GRID           │  DETAILS    │
│  (árvore)  │  (virtualizado, scroll infinito,      │  PANE       │
│ ⊟ Este PC  │   slider de zoom 64→512px,            │             │
│  ├─Imagens │   badges: tipo, rating, keywords)     │ ▸ Preview   │
│ ⊞ Offline  │                                       │ ▸ Metadados │
│ ⊟ Nuvem    │  Tabs: [Pasta] [Busca] [Galeria X]    │ ▸ Keywords  │
│ ▸ Keywords │                                       │ ▸ Histogram │
│ ▸ Galerias │  Barra inferior: itens · fila ·       │             │
│            │  [tarefas] → janela de progresso      │             │
└────────────┴───────────────────────────────────────┴─────────────┘
```

Princípios:

- **Menu bar tradicional** (Arquivo · Editar · Exibir · Imagem · Organizar ·
  Ferramentas · Ajuda>Sobre…): **todas** as funções do software acessíveis por menu —
  padrão nostálgico com visual moderno.
- **Toolbar de botões com ícones** abaixo do menu: posicionamento clássico de
  barras de ferramentas, botões modernos; **tooltip com descrição** ao passar o mouse.
- **3 painéis colapsáveis** (nav / grid / detalhes), grid como protagonista.
- **Árvore real no painel esquerdo**: linhas conectoras ligando filhos aos pais e
  toggles **[+]/[−]** para expandir/recolher.
- **Tabs** no grid: cada pasta, busca ou galeria abre em aba — substitui as janelas MDI.
- **Modo Viewer** separado: fullscreen/imersivo para visualizar e slideshow;
  retorna ao grid com `Esc`.
- Painel de detalhes contextual: mostra metadados/keywords do item sob o cursor/seleção.
- Temas **claro/escuro** seguindo o Windows; backdrop Mica.
- **Barra de status** com fila de tarefas: clicar no item de tarefas abre uma
  **janela de tarefas em background** — lista das tarefas em execução, barras de
  progresso e **tempo estimado de conclusão** quando aplicável (pausar/cancelar).

---

## 4. Recursos NOVOS (ausentes no ThumbsPlus)

Paridade com o original é o piso; estes são os diferenciais modernos:

1. **Formatos modernos:** AVIF, HEIC/HEIF, WebP (animado), JPEG XL, SVG, PDF (preview),
   PSD atualizado, RAW moderno via LibRaw, vídeo via FFmpeg (MP4/MKV/WebM...).
2. **Metadados padrão de mercado:** leitura/escrita de EXIF, IPTC e **XMP** (embed +
   sidecar `.xmp`), ratings 1–5 estrelas, color labels e flags (pick/reject) —
   interoperável com Lightroom/digiKam.
3. **Busca por duplicatas** com perceptual hash (pHash/dHash) — mais confiável que
   as "image metrics" do original.
4. **Busca por similaridade** modernizada: embeddings de cor/layout e,
   opcionalmente, modelo local (ONNX/CLIP) para similaridade semântica.
5. **IA opcional e plugável** — estritamente **opt-in (desligada por padrão)**:
   framework de provedores de IA (modelos locais via ONNX Runtime ou APIs externas,
   configurados pelo usuário) para auto-tag, busca de imagem por conteúdo,
   detecção de faces, filtragem por critérios visuais e **detecção de conteúdo
   sensível/obsceno (NSFW)**. Nada executa sem o usuário habilitar e configurar
   o provedor; tudo pode rodar 100% local, sem nuvem.
6. **Visão de mapa**: plotar fotos com GPS (EXIF) em mapa (tiles OpenStreetMap).
7. **Timeline**: agrupamento por data (ano/mês/dia) além da árvore de pastas.
8. **Watch folders**: pastas monitoradas que indexam novos arquivos automaticamente.
9. **Engine de batch visual**: pipeline em lista de passos com preview do resultado *(implementado)*
   em uma imagem de exemplo antes de aplicar (evolução dos "sets").
10. **Galerias web modernas**: export como site estático responsivo (HTML5) ou álbum
    compartilhável; templates atuais em vez de tabelas HTML dos anos 2000.
11. **Integração Windows 11**: menu de contexto do Explorer, `Share` do Windows,
    jump list, notificações toast para tasks em background.
12. **Internacionalização**: pt-BR e en-US no lançamento, arquitetura para mais idiomas.
13. **Modo portátil** + catálogo em qualquer drive (o original já permitia — manter).
14. **Importador de catálogo ThumbsPlus** (`.tpdb8`/SQLite): migrar thumbnails,
    keywords, anotações e galerias de usuários que migram — grande atrativo inicial.
15. **API de plug-ins**: decodificadores de formato e passos de batch extensíveis
    (equivalente moderno aos plug-ins 8bi/OLE).
16. **Atualização automática via GitHub Releases** — implementada **desde o início
    (Fase 0/1)**, para que beta testers recebam correções sem reinstalar: checagem
    de versão na abertura e sob demanda, download do pacote, instalação
    auto-atualizável (**Velopack** — sucessor do Squirrel, delta updates),
    canais **stable/beta** selecionáveis pelo usuário, telemetria de crash opt-in.
17. **Armazenamento remoto/nuvem como volume do catálogo**: OneDrive, Google Drive,
    SharePoint, FTP, SFTP, WebDAV, S3 e outros, montados na árvore de navegação
    como volumes normais. Thumbnails e metadados ficam no catálogo; o arquivo só é
    baixado sob demanda (visualizar/editar), com cache local — combinável com o
    suporte a volumes offline.
18. **Banco de dados escolhido pelo usuário**: na criação do catálogo o usuário
    seleciona o provider — SQL Server (incl. LocalDB embutido como padrão local),
    PostgreSQL, Oracle, MySQL/MariaDB ou outro provider EF Core instalável.
    SQLite é oferecido como opção **single-instance** (sem concorrência — um
    lockfile `.mwlock` bloqueia segunda instância do app no mesmo arquivo).
19. **Uso concorrente do catálogo**: várias instâncias do MediaWorks — no mesmo
    computador ou em máquinas diferentes na rede — trabalham sobre o mesmo banco
    simultaneamente, com controle de concorrência otimista (`rowversion`/
    `xmin` conforme o provider) e resolução de conflitos. Todos os providers
    suportados são client/server; LocalDB cobre o caso de multi-instância local.
20. **Formatos 3D** (inéditos vs. original): OBJ, STL, FBX, glTF/GLB, 3MF, PLY
    (avaliar STEP/IGES) — thumbnail renderizado em ângulo padrão e preview 3D
    interativo (rotacionar/zoom). Vídeo cobre containers/codecs modernos via
    FFmpeg, além do que o DirectShow alcançava.
21. **Escopo evolutivo**: o projeto aceita incorporar melhorias detectadas ao
    longo do desenvolvimento — registrar em "Backlog de ideias" (seção 8).

---

## 5. Modelo de dados (rascunho)

Entidades principais do catálogo (schema comum a todos os providers):

- `volumes` — discos/removíveis/offline **e remotos** (serial/endpoint, label, tipo:
  local, removível, onedrive, gdrive, sharepoint, ftp, sftp, webdav, s3...,
  credencial ref., status online/offline).
- `folders` — árvore indexada por volume.
- `files` — registro por arquivo (path, hash parcial, tamanho, datas, dims, formato).
- `thumbnails` — blob ou ref. externa + tamanho + pHash + métricas de similaridade.
- `keywords` / `file_keywords` — keywords hierárquicas.
- `annotations` — texto longo por arquivo.
- `galleries` / `gallery_items` — coleções com ordem manual.
- `user_fields` / `file_fields` — campos customizados por catálogo.
- `metadata` — EXIF/IPTC/XMP extraídos (colunas-chave + JSON bruto).
- `batch_sets` — pipelines salvos (JSON de passos).
- `tasks` — fila de trabalho em background.
- `saved_searches` — buscas salvas / found lists.

---

## 6. Fases de desenvolvimento

Marcos sequenciais; cada fase entrega algo utilizável. Detalhar critérios de
aceite ao iniciar cada fase.

### Fase 0 — Fundação
- [x] Criar solução .NET 8 **WPF + WPF UI** (decisão tomada: WPF, não WinUI 3).
- [x] CI (GitHub Actions), versionamento semântico, licença do projeto.
- [x] Pipeline de release: GitHub Actions publicando artefatos em GitHub Releases
      (tag `v*` → zip win-x64; Velopack quando o app for empacotado).
- [x] **Auto-update desde o início** (requisito do dono): checagem de novas
      versões via GitHub Releases implementada (canais stable/beta); download +
      instalação automática completa depende de empacotamento (Velopack/vpk).
- [x] Esqueleto: shell WPF Fluent com 3 painéis, menu bar tradicional, toolbar
      com tooltips, temas, navegação por abas, janela de tarefas com progresso/ETA.
- [x] Schema inicial + camada de dados **multi-provider (EF Core)**: SQL Server
      LocalDB (padrão) e PostgreSQL; concorrência otimista (rowversion/xmin);
      providers Oracle/MySQL na Fase 8.
- [x] **Abstração de storage (VFS)**: interface `IStorageProvider` — implementação
      local primeiro; design já contempla volumes remotos/nuvem e concorrência.

### Fase 1 — Core do catálogo (MVP navegável)
- [x] Scanner de pastas + fila de thumbnails em background (multi-thread).
- [x] Decoders raster comuns via SkiaSharp (JPEG/PNG/GIF/BMP/WebP/AVIF*).
- [x] Grid virtualizado (`VirtualizingWrapPanel` com recycling).
      _(zoom, seleção múltipla e ordenação (nome/data/tamanho/tipo) feitos;
      virtualização WrapPanel pendente)_
- [x] Árvore de pastas + drives; operações de arquivo
      (renomear/excluir/copiar/mover — disco + catálogo via VFS).
- [x] **Navegação estilo ThumbsPlus**: "Este PC" lista os drives do
      computador sempre; expandir mostra o filesystem real (lazy); abrir uma
      pasta **indexa só os arquivos dela** (sem filhas) — desligável em Opções;
      menu de contexto: "indexar pasta" e "indexar pasta e subpastas".
- [x] Viewer de imagem (zoom por rodinha, navegação ←/→, Esc) + resumo EXIF.
- [x] Painel de detalhes (preview + metadados básicos).

### Fase 2 — Organização
- [x] Keywords: atribuição em lote via diálogo (criação automática, sem duplicatas)
      — hierarquia e painel de gerenciamento pendentes.
- [x] Annotations por arquivo (diálogo) + campos definidos pelo usuário
      (crear/listar, asignar a selección, visibles en el panel de detalhes).
- [x] Ratings 0–5, color labels (XMP) e flags pick/reject — indicadores no card;
      leitura/escrita XMP/IPTC no arquivo pendente.
- [x] Duplicatas por perceptual hash (Ferramentas ▸ Encontrar duplicatas).
- [x] Galleries (coleções): criar, adicionar seleção, abrir como aba via diálogo
      ou nó na árvore — reordenação manual pendente.
- [x] Busca global: nome/extensão/keywords/anotações (caixa na toolbar → aba de
      resultados); nó Keywords no árbol abre aba por keyword; búsquedas salvas
      (nó "Búsquedas"); "salvar resultados como galeria" (found list).
      resultados) + **búsquedas guardadas** (nombrar, re-ejecutar desde el
      árbol, borrar) — campos, datas y queries booleanas pendentes.

### Fase 3 — Formatos avançados
- [x] **RAW** via LibRaw (Sdcb.LibRaw + runtime win64): CR2/CR3/NEF/ARW/
      DNG/RAF/ORF/RW2… — preview JPEG embutido (rápido) + fallback demosaic
      completo; EXIF extraído por MetadataExtractor. Validado com DNG real.
- [x] **PSD, AVIF, HEIC, JPEG2000, JXL, TIFF multipage, ICO** via
      `MagickThumbnailService` (ImageMagick Q8-x64): fallback quando
      SkiaSharp/WIC não decodificam — maior quadro para multipage/ICO.
      Testado: PSD/AVIF/JP2 gerados e relidos com pixel conferido.
- [x] Vetores: **SVG/SVGZ** via Svg.Skia e **WMF/EMF** via GDI+
      (MetafileThumbnailService) — direto no pipeline de thumbs.
- [x] **PDF preview** via PDFium (Docnet.Core): primeira página renderizada
      nativamente — não depende de handler de thumbnail instalado no Windows.
- [x] Vídeo/áudio via FFmpeg **opcional** (FfmpegThumbnailService):
      vídeo → frame JPEG em segundo configurável (Opções, padrão 10s);
      áudio → waveform PNG. Binário detectado em ffmpegPath/PATH/<app>/ffmpeg;
      sem FFmpeg cai no shell thumbnail. Preview de vídeo: pendente.
- [x] **Formatos 3D** (STL binário/ascii, OBJ): thumbnail via renderizador
      por software próprio (isométrico + flat shading, sem engine externa).
      (glTF/GLB/FBX/PLY/3MF: parsing pendente)
      preview 3D interativo.
- [x] Fontes TTF/OTF/TTC: thumbnail = specimen renderizado (AaBb + família).
      (preview de charset, instalar/remover: pendente)
- [x] ZIP como pasta navegável (duplo-clique abre aba com thumbs extraídos).
- [x] Arquitetura de plug-ins de decodificação — API pública v1 (docs/PLUGINS.md).

### Fase 4 — Busca avançada e duplicatas
- [x] aHash 64-bit nos thumbnails + busca de duplicatas quase idênticas
      (distância de Hamming) — dHash e exatas pendentes.
- [x] Similaridade visual: pHash (imagens parecidas) e cor dominante
      (AvgColor nos thumbs), aba de resultados ordenada por semelhança.
- [x] Buscas salvas (nó "Búsquedas", critérios em JSON); **galerias
      inteligentes** dinâmicas por regra (kind/rating/keyword/nome).
- [x] Mídia offline: volumes offline marcados na árvore, thumbs navegáveis
      offline, prompt "conecte a mídia" com Repetir/Cancelar.

### Fase 5 — Edição e batch
- [x] Ferramentas de edição: crop (viewer), rotação, conversão, redimensionar,
      marca d'água, renomear — e filtros: cinza/sépia/inverter, auto-levels,
      brilho/contraste ±, nitidez, desfoque.
      _(rotate 90/180/270, convert JPEG/PNG/WebP/BMP e resize com proporção_
      _já funcionam em lote via fila de tarefas; JPEG lossless pendente)_
- [x] **Batch engine**: passos composáveis (rotate/filter/watermark/crop/convert/
      resize/rename/rating/flag/label/keyword), sets nomeados persistidos em
      settings, set chamando set (recursão ≤8), renomeação com `*`/`#`,
      agrupamento por volume (índice sequencial correto) — `BatchEngine` +
      `BatchDialog`. _(preview em imagem de exemplo e log detalhado pendentes)_
- [x] Conversão de formato, rotação, redimensionar, renomear em lote
      (padrão `*`/`#` estilo ThumbsPlus) — via fila de tarefas.

### Fase 6 — Saída
- [x] Slideshow em tela cheia (F11) com intervalo e ordem aleatória
      configuráveis.
- [x] Impressão: diálogo de opções (1-6 colunas N-up, legendas
      nenhuma/nome/nome+dims/nome+data, moldura fina, cabeçalho com
      título+data+contagem, rodapé com paginação).
- [x] Contact sheets + impressão (PrintDialog, grid N-upp com rodapé).
- [x] Export de galeria web estática (HTML5 responsivo: index.html +
      thumbs + imagens, com rating/keywords).
- [x] Papel de parede (menu de contexto). (Share do Windows: pendente)

### Fase 7 — Aquisição e utilitários
- [x] Aquisição via scanner/câmera (WIA COM; TWAIN: pendente).
- [x] Screen capture com auto-save na pasta catalogada.
- [x] Watch folders: FileSystemWatcher por volume local com debounce →
      re-scan automático (Opções, default ligado).
- [x] CLI headless: `mediaworks.exe scan|thumb|stats|find|export`.
- [x] Timeline (anos lazy na árvore) + **mapa GPS interativo**
      (WebView2 + Leaflet/OpenStreetMap, marcadores do catálogo).

### Fase 8 — Nuvem, rede e ecossistema
- [ ] **Storage providers de nuvem**: OneDrive, Google Drive, SharePoint
      (WebDAV/S3 a seguir) — autenticação OAuth: depende de registro de apps.
      (**FTP e SFTP prontos**: providers VFS, scan, credenciais DPAPI,
      thumbs sob demanda, viewer via stream.)
- [x] **Providers de banco adicionais**: Oracle (`Oracle.EntityFrameworkCore`) e
      MySQL/MariaDB (Pomelo) ligados na fábrica e na UI de novo catálogo.
      Testados E2E via WSL: PostgreSQL 18 e MariaDB 11.8 (schema + CRUD).
      Oracle: aguarda servidor.
- [x] **Migração entre providers**: `CatalogMigrationService` copia o catálogo
      inteiro fonte→destino com thumbnails, remapeando IDs (menu Arquivo →
      "Migrar catálogo para outro banco…"). Validado E2E: LocalDB → PostgreSQL,
      177.905 arquivos + thumbs em 44s.
- [x] **Concorrência multi-instância**: heartbeat de sessão por catálogo
      (tabela CatalogSessions + contador na status bar) + rowversion/xmin
      otimista por provider. (resolução de conflitos via UI: pendente)
- [x] **Importador de catálogo ThumbsPlus** (`.tpdb8` JET 4.0 via JetDatabaseReader
      gerenciado — sem OLE DB): volumes, árvore de pastas, arquivos, thumbnails
      (base64 → blob + pHash + cor média na importação), rating, keywords,
      anotações, galerias, campos de usuário e buscas salvas (SQL legado).
      Validado E2E: 177.905 arquivos + thumbs em ~12 min contra LocalDB
      (`_setup/import-e2e`). Variante SQLite do ThumbsPlus: pendente.
- [x] API de plug-ins pública v1 — contratos em MediaWorks.Core.Plugins
      (thumbnail renderers + passos de batch), loader com ALC por plugin em
      <DataDir>/plugins, IPluginHost com pasta de dados e log; doc: docs/PLUGINS.md.
      Pendente v2: providers de storage/IA e hooks de UI.
- [x] Manutenção: "Limpar catálogo" remove entradas sem arquivo físico
      (verify missing). (compactar/reindex por provider: pendente)
- [x] i18n: pt-BR + en-US — Strings.resx + satellite en, markup `{loc:Loc}`,
      seletor de idioma em Opções (reinício necessário), ~330 strings cobertas
      (XAML + status bar + diálogos + MessageBoxes).

### Fase 9 — Polish e release
- [x] Modo portátil (zip com marcador `MediaWorks.portable` → dados em <exe>\Data;
      também MEDIAWORKS_PORTABLE=1) + auto-update Velopack. _(MSIX pendente)_
- [~] Performance: alvo de 1M+ itens por catálogo; grid fluido em coleções grandes.
      Validado em catálogo sintético de 300k no PostgreSQL: contagens 0,16s,
      busca 0,28s, similares 0,51s, duplicatas exatas 15,5s/22MB
      (~3min extrapolado p/ 1M — tarefa de fundo). Grid virtualizado
      (VirtualizingWrapPanel recycling, ~90 containers para 2k+ itens).
      Pendente: tuning fino acima de 1M real.
- [x] Telemetria opt-in de crash; documentação de usuário; site do produto.
      Handler global (dispatcher/appdomain/task) grava logs/crash-*.log
      + toggle opt-in "crashReporting" em Opções (envio aguarda endpoint
      público) + guia docs/USO.md + site https://anducore.github.io/anducore-mw/
      (GitHub Pages a partir de docs/index.html).

### Fase 10 — Extras (pós-1.0)
- [x] **Provedores de IA (opt-in, desligados por padrão)**: `OnnxAiProvider`
      (CLIP-style ONNX local — embeddings imagem/texto via BPE próprio, auto-tag
      e NSFW zero-shot; pasta do modelo configurável) + `ExternalApiAiProvider`
      (API compatível OpenAI/LM Studio/Ollama — tags e NSFW via visão, embeddings
      de texto). Chave de API protegida por DPAPI (`ProtectedSecrets`).
      Fila: auto-tag/keywords, "Gerar embeddings" (`FileItem.EmbeddingJson`),
      score NSFW em metadados; busca semântica por texto (cosseno) via menu
      Ferramentas. Validado E2E com `Xenova/clip-vit-base-patch32` quantizado
      (aceita image/text_encoder.onnx ou vision/text_model*.onnx + vocab.json +
      merges.txt na pasta do modelo).
      **Detecção de faces**: YuNet ONNX (opencv_zoo, ~230KB) — coloque
      `face_detection*.onnx` na mesma pasta do modelo; menu Ferramentas →
      "Detectar rostos (IA)" grava caixas + landmarks 5-pontos normalizados
      em `MetadataJson.faces`. Validado E2E em thumbs reais.
      (filtros visuais por IA: pendente)
- [x] Companheiro web (LAN): Kestrel embutido, opt-in via Ferramentas,
      somente-leitura — volumes→pastas→grid de thumbs+busca em
      http://<ip>:8765 para celular/navegador da mesma rede.

---

## 7. Riscos e observações

- **Não clonar UI/assets do ThumbsPlus** — paridade funcional apenas.
- **Sem banco embutido**: todo catálogo depende de um engine externo. Mitigação:
  SQL Server LocalDB embutido como padrão + **SQLite opcional para single-instance**
  (sem servidor nenhum, ideal p/ modo portátil) — mas LocalDB/SQLite não aceitam
  concorrência de rede; para multi-instância em rede o usuário precisa de
  SQL Server completo/PostgreSQL/Oracle/MySQL. Deixar isso claro na UX
  de criação de catálogo e avaliar também PostgreSQL embutido como alternativa.
- **Concorrência**: multi-instância simultânea exige versionamento otimista em
  todas as tabelas mutáveis, fila de tarefas com locking (`FOR UPDATE`/`UPDLOCK`)
  e tratamento de deadlock/retry — projetar desde o schema inicial, não depois.
- `.tpdb8` é Access JET 4.0 — resolvido com `JetDatabaseReader` (leitor 100%
  gerenciado, sem OLE DB/ACE). Resta a variante SQLite (`.tpdb8s`?) do ThumbsPlus.
- HEIC/AVIF/JXL dependem de codecs (WIC extensions ou DLLs bundled) — resolver licenciamento.
- **Providers de nuvem**: OAuth por serviço, rate limits, mudanças de API — manter
  cada provider isolado atrás da VFS para falhas não derrubarem o catálogo.
- **IA**: privacidade (envio de imagens a APIs externas exige consentimento claro),
  tamanho de modelos locais e licenciamento dos modelos/provedores.
- **Formatos 3D**: engine de renderização (HelixToolkit, Assimp ou similar) e
  formatos complexos (STEP) podem exigir dependências extras — avaliar caso a caso.
- Escopo é grande: manter MVP enxuto (Fases 1–2) para validar a base antes do resto.

---

## 8. Backlog de ideias

Melhorias detectadas durante o desenvolvimento entram aqui antes de virar escopo.

_(vazio por enquanto)_
