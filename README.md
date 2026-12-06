<p align="center">
  <img src="Assets/logo_round.png" width="110" alt="Vellum">
</p>

<h1 align="center">Vellum</h1>

<p align="center">
  Desenhe, escreva e marque por cima de qualquer coisa na tela do Windows: aulas, vídeos, jogos, apresentações.
</p>

---

## O que o Vellum faz

Uma barra pequena fica flutuando por cima de tudo. Pela barra você escolhe o que quer fazer e risca direto na tela, sem abrir outro programa e sem minimizar nada.

- **Caneta, marca-texto e texto**: escreva à mão livre, destaque partes da tela ou clique e digite.
- **Formas**: linha, seta, círculo e retângulo. Segure `Shift` para formas perfeitas e ângulos de 45°.
- **Mover e editar depois**: arraste, aumente ou diminua o que já desenhou. Arraste no vazio (ou use `Shift + clique`) para selecionar vários itens juntos, troque cor ou espessura do que está selecionado e duplique com `Ctrl + C` / `Ctrl + V`. Dê dois cliques num texto para editar.
- **Tinta que some sozinha**: ótima para apontar algo rápido. São 4 velocidades.
- **Borracha, desfazer e refazer**: uma passada da borracha volta inteira com um só `Ctrl + Z`.
- **Quadro**: fundo branco, bege, cinza ou negro para usar a tela como lousa, com opção de ativar **quadriculado** por cima de qualquer fundo.
- **Print da tela**: recorte uma área ou pegue a tela inteira, já copiado para colar onde quiser. Dá para colar o print de volta e desenhar por cima.
- **Imagens e GIFs flutuantes**: cole uma imagem ou GIF animado com `Ctrl + V`, fixe no lugar para não mover sem querer e ajuste a opacidade.
- **Não atrapalha**: com a seta normal, o clique passa direto para os programas de baixo, mesmo com desenhos na tela.
- **Do seu jeito**: tema claro ou escuro, barra discreta (fica transparente quando o mouse sai), 4 cores rápidas salvas, escolha de cor em degradê, direção de abertura da barra (baixo, cima, esquerda ou direita) e opção de iniciar com o Windows já recolhido.
- **Cabe na barra de tarefas**: o ícone recolhido tem tamanho compacto e lembra exatamente onde você o deixou.
- **Vários monitores**: desenha no monitor da barra ou em todos (opção nas Configurações).

Tudo roda só no seu computador. Nada é enviado para a internet.

## Como instalar

1. Vá em **[Releases](../../releases)** e baixe o arquivo `Vellum-vX.X.X-win-x64.zip` da versão mais nova.
2. Extraia o zip e abra o `Vellum.exe`. Não precisa instalar nada.
3. Na primeira vez, o Windows pode mostrar "O Windows protegeu o computador". Isso acontece porque o programa não tem assinatura digital paga. Clique em **Mais informações** e depois em **Executar assim mesmo**.

Funciona no Windows 10 e 11 (64 bits).

## Como usar

- **Arrastar a barra**: segure o círculo do topo e arraste.
- **Recolher ou abrir a barra**: clique no círculo do topo.
- **Botões com triângulo no canto**: abrem mais opções ao lado.
- **Fechou a barra sem querer?** Ela continua no ícone perto do relógio do Windows. Clique nele para reabrir.

### Atalhos (só funcionam com o Vellum em uso)

| Tecla | O que faz |
|---|---|
| `Esc` | Volta para a seta normal |
| `Ctrl + Z` | Desfaz |
| `Ctrl + Y` ou `Ctrl + Shift + Z` | Refaz |
| `Ctrl + C` | Copia os itens selecionados no modo Mover |
| `Ctrl + V` | Cola os itens copiados ou um print/imagem/GIF da área de transferência |
| `Shift` (desenhando) | Forma perfeita e ângulo de 45° |
| `Shift + Ctrl` (desenhando) | Linha de ponta a ponta da tela; círculo a partir do centro |
| `Delete` | Apaga o item selecionado no modo Mover |

## Para desenvolvedores

Feito em C# com WPF e .NET 10.

Rodar a partir do código:

```powershell
dotnet run --project CanetaMagica.csproj
```

Gerar o executável único (o mesmo dos Releases):

```powershell
dotnet publish CanetaMagica.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```
