# MediaWorks — Guia do usuário

Catalogador de mídia para Windows 11: thumbnails em banco de dados, organização,
busca, edição em lote e IA opcional. Sucessor espiritual do ThumbsPlus.

## Instalação e atualização

- **Instalador**: `MediaWorks-beta-Setup.exe` (GitHub Releases) — instala por
  usuário, sem administração. O app **verifica atualizações ao iniciar**
  (Opções → desligável) e aplica sozinho com um clique no banner.
- **Portátil**: o zip contém o marcador `MediaWorks.portable` — com ele, dados
  e configurações ficam em `<exe>\Data` em vez de `%LOCALAPPDATA%\MediaWorks`.
- O catálogo padrão usa **SQL Server LocalDB** (instalado junto ao Windows via
  `scripts/Install-LocalDB.ps1` se ausente). PostgreSQL, MySQL/MariaDB e Oracle
  também são suportados — escolha em *Arquivo → Novo catálogo*.
- **SQLite (instância única)**: opção para uso sem servidor — o arquivo `.mwdb`
  fica em `Data Source` e, se o caminho for relativo (padrão sugerido), é
  resolvido dentro de `DataDir`. No modo portátil o catálogo viaja junto com o
  app no pendrive. **Apenas uma instância** pode abrir um `.mwdb` por vez
  (um lockfile `.mwlock` bloqueia a segunda); para catálogo compartilhado em
  rede use um engine client/server.

## Catálogos

*Arquivo → Novo catálogo* cria um catálogo novo (escolha o banco e a connection
string); *Abrir catálogo* abre um existente. Por padrão o último catálogo usado
reabre ao iniciar — desligável em Opções → "Lembrar catálogo aberto". Opções →
"Lembrar pasta aberta" reabre também a última pasta visitada.

*Arquivo → Gerenciar catálogos* lista todos os catálogos conhecidos: abrir
(duplo clique), criar novo, abrir outro por connection string, **renomear**
(ex.: "Pessoal", "Trabalho") e remover da lista (não apaga o banco). Trocar de
catálogo fecha todas as abas e a árvore — o app volta ao estado recém-aberto.
*Ferramentas → Migrar catálogo* copia tudo (inclusive thumbnails) para outro
banco — serve para backup e para trocar de provider. *Limpar catálogo* remove
entradas cujos arquivos físicos sumiram.

## Digitalizar e organizar

- **Navegar já indexa**: "Este PC" mostra os drives do computador sempre; abrir
  uma pasta indexa **somente os arquivos dela** (não recursivo) e gera as
  thumbnails — desligável em Opções. Botão direito na pasta: *Indexar esta
  pasta* ou *Indexar pasta e subpastas*.
- **Digitalizar pasta** (toolbar/Ctrl+D): indexa nome, tamanho, datas, dimensões,
  EXIF/IPTC/XMP e gera thumbnail + hash perceptual — recursivo.
- **Volumes remotos** FTP/SFTP: digitalizar pasta remota; credenciais guardadas
  criptografadas (DPAPI); o visualizador abre via stream.
- **Organização**: rating (0-5 ★), flag (pick/reject/none), etiqueta de cor,
  keywords, anotação, campos de usuário, galerias e buscas salvas.
- A **árvore** à esquerda agrupa por volume, pasta, galeria, busca salva e nós
  especiais (Favoritos, Timeline por ano, Mapa GPS, Rostos, Nuvem/rede).

## Busca

- Caixa global (nome + keywords) e **Busca avançada** (extensão, tipo, tamanho,
  datas, rating, flag, etiqueta, keyword, pasta) com salvar/carregar.
- **Duplicatas** (Ferramentas): comparação exata de hashes perceptuais com
  tolerância ajustável (0-64; padrão 8). **Similares** e **cores similares**
  a partir do arquivo selecionado.
- **Mapa (GPS)**: todos os arquivos com EXIF GPS num mapa interativo.
- **Companheiro web (LAN)**: Ferramentas → liga um servidor somente-leitura em
  `http://<seu-ip>:8765` — navegue pelo catálogo no celular da mesma rede.

## Edição e batch

- No arquivo ou na seleção: rotacionar, filtros (cinza, sépia, inverter,
  auto-levels, sharpen, blur, brilho/contraste), marca d'água, crop interativo
  no visualizador, converter formato, redimensionar (cópia), renomear (F2 e
  em lote com padrões `*`/`##`), papel de parede, copiar/mover.
- **Batch** (Imagem → Lote…): componha passos (rotate/filter/watermark/crop/
  convert/resize/rename/rating/flag/label/keyword/set), salve sets nomeados,
  **pré-visualize** no primeiro arquivo e execute — com log por arquivo em
  `DataDir/logs/batch-*.log`.

## Formatos suportados

Imagens comuns (Skia), RAW de câmera (LibRaw), PSD/AVIF/JPEG2000 (Magick.NET),
SVG/SVGZ/WMF/EMF (vetores), PDF (PDFium), fontes TTF/OTF (specimen), modelos 3D
(STL/OBJ, renderizador próprio), ZIP como pasta navegável, e vídeo/áudio via
thumbnail do Windows — ou **FFmpeg opcional** (Opções): frame em segundo
configurável para vídeo e waveform para áudio. Na primeira execução sem FFmpeg
detectado, o app oferece instalação automática (~90 MB, build oficial gyan.dev)
— instala em `DataDir/ffmpeg/ffmpeg.exe`, sem mexer no PATH nem exigir admin.
Formatos extras via **plugins**
(`DataDir/plugins`, ver `docs/PLUGINS.md`).

**Opções → Formatos** lista todos os formatos suportados, agrupados por tipo
(imagens, RAW, vídeos, áudio, fontes, vetores, 3D, documentos, arquivos
compactados), com uma caixa por extensão e caixa de grupo para marcar/desmarcar
o tipo inteiro. Extensões desmarcadas **não são catalogadas nem exibidas** —
arquivos já catalogados ficam ocultos (não apagados) e voltam ao reabilitar.

## IA (opcional, desligada por padrão)

Opções → provedor: **modelo local ONNX (CLIP)** — baixe `image_encoder.onnx`,
`text_encoder.onnx` e `tokenizer.json` numa pasta — ou **API externa**
(OpenAI-compatible: LM Studio, Ollama, etc.; chave guardada com DPAPI).
Com provedor ativo: auto-tag, embeddings, busca semântica, score NSFW e
**detecção de rostos** (modelo YuNet ONNX na mesma pasta; overlay no
visualizador + nó "Rostos" na árvore).

## Slideshow, impressão e exportação

- **Slideshow** (F11): tela cheia, intervalo e ordem aleatória configuráveis.
- **Imprimir** (contact sheet): 1-6 colunas, legenda (nome/dimensões/data),
  moldura, cabeçalho e rodapé opcionais.
- **Exportar galeria web**: gera um site HTML5 estático dos itens.
- **CLI headless**: `mediaworks.exe scan|thumb|stats|find|export` para scripts.

## Dados e logs

- Dados do app: `%LOCALAPPDATA%\MediaWorks` (ou `<exe>\Data` no portátil):
  settings, segredos (DPAPI), `plugins/`, `logs/` (batch, plugins, crash).
- Relatórios de erro são gravados localmente em `logs/crash-*.log`; o envio
  à Anducore é **opt-in** (Opções) e só ocorre quando houver endpoint.
