# Prompt de Projeto — App de Desenho na Tela (Windows 11)

Use este texto como base completa para construir o aplicativo. Ele combina o layout vertical flutuante dos prints com as melhorias escolhidas, sem atalhos globais de teclado.

---

## 1. Objetivo
Criar um aplicativo leve para Windows 11 que fica sempre por cima dos outros programas, permitindo desenhar, escrever, mover elementos já desenhados e tirar prints recortados da tela. Todo o controle é feito por clique na barra flutuante (sem atalhos globais de teclado).

## 2. Como a tela de desenho funciona
- Uma janela transparente cobre toda a tela e se adapta a vários monitores e diferentes escalas de zoom do Windows.
- A janela alterna entre três estados:
  - **Modo mouse:** os cliques passam direto para os programas de baixo, mesmo com desenhos visíveis.
  - **Modo desenho:** o mouse risca, cria formas, escreve ou apaga por cima da tela.
  - **Modo editar/mover:** permite clicar em textos, setas e formas já desenhados na tela para arrastar, redimensionar ou editar o texto sem precisar apagar e refazer.
- Os desenhos ficam separados em camadas internas (traço livre, formas e texto) para manter a edição, a borracha e o histórico sempre precisos.
- O aplicativo roda 100% local e deixa um ícone perto do relógio do Windows para reabrir a barra caso ela seja fechada.

## 3. Layout da barra flutuante
- **Visual geral:** barra vertical fina, sempre no topo, com destaque azul claro no botão ativo e um pequeno triângulo no canto inferior direito dos botões que abrem submenu lateral.
- **Tema e discrição:** suporta **tema claro** (como nos prints) e **tema escuro**, além da opção de **barra discreta** que fica levemente transparente quando o mouse não está em cima dela (voltando a 100% ao passar o mouse).
- **Modo recolhido:** mostra apenas o círculo no topo (ponta de caneta) e um botão quadrado azul abaixo com o ícone de olho fechado.
- **Submenus:** abrem ao lado da barra em caixas cinza escuras (exceto o menu final, que abre em lista limpa seguindo o tema escolhido).

### Ordem dos botões (de cima para baixo)
1. **Topo (círculo com ponta de caneta):** arrasta a barra para qualquer lugar da tela e recolhe ou abre a barra.
2. **Olho:** mostra ou esconde todos os desenhos na tela (alterna entre olho aberto e fechado).
3. **Cursor** *(abre submenu)*:
   - Seta normal (clique passa direto para os outros programas).
   - Cursor com destaque visual ao redor da seta.
   - Selecionar e mover desenhos (arrastar, redimensionar ou editar textos e formas já colocados na tela).
4. **Tinta que some sozinha** *(abre submenu)*:
   - Desligado por padrão (tinta fixa).
   - Quatro velocidades de desaparecimento automático (da mais rápida até a mais lenta).
5. **Caneta** *(abre submenu)*:
   - Caneta de traço livre.
   - Marca-texto semitransparente.
   - Ferramenta de texto (ícone `A`) para clicar e digitar direto na tela.
6. **Formas** *(abre submenu)*:
   - Linha reta.
   - Círculo ou elipse.
   - Retângulo ou quadrado.
   - Seta.
7. **Borracha:** apaga traços desenhados na tela.
8. **Tamanho do traço** *(abre barra horizontal para os dois lados)*:
   - Cinco tamanhos, do bem fino ao bem grosso, com o tamanho escolhido sempre centralizado na barra.
9. **Desfazer:** desfaz a última ação.
10. **Refazer:** refaz uma ação desfeita.
11. **Lixeira:** limpa todos os desenhos da tela de uma vez.
12. **Quadro** *(abre submenu)*:
    - Quadro branco (fundo branco cobrindo a tela atrás dos desenhos).
    - Quadro negro (fundo escuro cobrindo a tela atrás dos desenhos).
13. **Câmera** *(abre submenu)*:
    - **Recortar área:** seleciona um pedaço da tela com o mouse (incluindo os desenhos) e já copia automaticamente para colar em qualquer lugar, com opção de salvar imagem.
    - **Tela inteira:** captura a tela completa com os desenhos (copia e/ou salva).
14. **Menu / Prancheta** *(abre lista à direita)*:
    - Sobre
    - Ajuda
    - Configurações (tema claro/escuro, barra discreta, pasta padrão de prints)
    - Fechar barra
15. **Cores na base:**
    - Grade pequena 2x2 com cores rápidas (azul claro, amarelo, rosa forte e preto).
    - Quadrado maior logo abaixo mostrando a cor atual (ao clicar, permite escolher outras cores).

## 4. Tecnologia sugerida
- Construir em **C# com .NET** (a plataforma nativa da Microsoft para programas de Windows), pois entrega janela transparente leve, desenho suave e compatibilidade direta com múltiplos monitores sem pesar na memória.

## 5. Diferenciais em relação ao Epic Pen
- Sem atalhos globais de teclado (tudo por clique).
- Possibilidade de mover, redimensionar e editar textos, setas e formas depois de desenhados.
- Botões dedicados de **Desfazer** e **Refazer**.
- Print por recorte de área com cópia automática para colar direto.
- Modo escuro e opção de barra discreta semitransparente quando o mouse sai de cima.
