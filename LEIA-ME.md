# ledz 2.2.1

Sincroniza as luzes RGB do PC, no estilo do SignalRGB, mas leve. Fala direto
com os aparelhos por USB: não precisa do OpenRGB, de driver nem de conta. A
internet só serve para procurar atualizações.

## Como usar

1. Extraia o zip. Se uma versão mais antiga já estiver instalada, o ledz
   pergunta se você quer atualizar e cuida do resto.
2. Feche o SignalRGB e outros programas de RGB. Se o ledz encontrar o
   SignalRGB, o OpenRGB ou o RGB Fusion abertos, ele pausa e avisa.
3. Abra `ledz.exe`. O programa não tem assinatura digital, então o Windows pode
   mostrar um aviso na primeira vez. Clique em **Instalar no PC** para criar
   atalhos na área de trabalho e no menu Iniciar. Não precisa de administrador.
   Para remover, use "Aplicativos instalados" no Windows.
4. Em **Dispositivos**, informe quantos LEDs há em cada fita ARGB. O valor
   inicial é 64. Clique em **Testar**: o primeiro LED fica verde e o último,
   vermelho. Se o vermelho não aparecer, diminua o número. Se sobrarem LEDs
   depois do vermelho, aumente. Use 0 nos headers sem nada ligado.
5. Em **Layout**, arraste as zonas para posições parecidas com as reais.
6. Em **Efeitos**, escolha um efeito.

## Aparelhos

| Aparelho | Situação |
|---|---|
| Placas Gigabyte com o chip IT5711 | Testado. Fitas ARGB LED por LED. O header 12V e as luzes da placa usam uma cor só |
| Wooting 80HE | Testado. Cor por tecla |
| Placas Gigabyte com RGB Fusion 2 por USB mais antigas (048D:5702, 8297 e 8950) | Em teste |
| Placas ASUS com Aura por USB (0B05:18F3, 1939, 19AF, 1AA6 e 1BED) | Em teste |
| Controlador de fitas de placas ASUS mais antigas (0B05:1867, 1872, 18A3 e 18A5) | Em teste |
| Placas ASRock com Polychrome por USB (26CE:01A2 e 01A6) | Em teste. O número de LEDs é o que está na BIOS ou no Polychrome; com exatamente 30, a placa informa o header como vazio |
| Placas MSI com Mystic Light por USB | Só reconhecidas. O ledz não envia nada a elas |

**Em teste** quer dizer que os comandos foram conferidos no OpenRGB e em placas
simuladas, mas ninguém confirmou numa placa de verdade. Elas começam
desligadas: em **Dispositivos**, ligue a chave e aceite o aviso. Se funcionar ou
não, conte em **Configurações > Reportar um problema**.

As placas em que as luzes não passam pelo USB (muitas das mais antigas) não
funcionam com o ledz: precisariam de um driver com acesso total ao PC.

Só foi testado na B850 AORUS ELITE WIFI7 e no Wooting 80HE. O mouse PRO X2
SUPERSTRIKE não informou nenhuma das funções de iluminação consultadas.

## Pelo telefone

Em **Configurações > Telefone**, ligue **Controlar pelo telefone** e leia o
código com a câmera. Ao ligar, o Windows pergunta se o ledz pode fazer
alterações: é para a firewall deixar passar o telefone. O telefone precisa estar no mesmo Wi-Fi. Só é preciso ler
uma vez.

- **Android:** a página oferece a aplicação do ledz. Instale-a e toque em
  **Abrir**: ela já abre ligada ao PC. O Android avisa que ela não vem da Play Store.
- **iPhone:** toque em Compartilhar e em **Adicionar à Tela de Início**.

- Vem desligado. Ligado, o próprio ledz serve a página na porta 47810, só para a
  rede de casa. Nada passa pela internet.
- A regra criada na firewall vale só para este `ledz.exe`, nesta porta e para
  aparelhos da mesma rede. Se mudar o ledz de pasta, ele pergunta de novo.
- Só entra quem tem a chave do código. **Desligar os telefones** cria outra. A
  ligação não é cifrada: não use numa rede pública.
- O PC em 3D usa a placa de vídeo, a placa-mãe e o número de módulos de memória
  que o Windows informa. A caixa e as ventoinhas são escolhidas em
  **Configurações > Meu PC**, com 10 caixas, 7 ventoinhas e peças pretas ou brancas.
- **Editar** cria a sua versão de um efeito, como no PC. As luzes mostram as mudanças
  na hora, e só ficam guardadas em Salvar. Os seus efeitos aparecem nos dois lados.
- Em **Configurações** estão a qualidade do 3D no telefone e alguns ajustes do PC:
  trocar de efeito sozinho, horário noturno e quadros por segundo.
- Se o endereço do PC mudar na rede, a aplicação do Android procura-o sozinha. No
  iPhone ou no navegador, leia o código de novo.

## Páginas

- **Efeitos:** 66 opções em quatro grupos (Básicos, Movimento, Ambiente e Ao
  vivo), com busca e favoritos (clique na estrela do cartão). Os de Ao vivo
  acompanham a tela ou o som do PC. Dá para ajustar todos os aparelhos juntos
  ou um só.
  Mudar algo com "Todos os aparelhos" selecionado substitui os ajustes
  separados.
- **Editar:** cria a sua versão de qualquer efeito, com nome, movimento,
  tamanho, direção, espelho e até 6 cores. A mudança aparece na hora nas luzes
  e só fica guardada em Salvar. O original não muda. As suas versões ficam no
  grupo **Meus** e em `%APPDATA%\ledz\efeitos`.
- **Layout:** o efeito é desenhado no quadro, e cada LED pega a cor do ponto em
  que está. Arraste para mover, puxe o canto para redimensionar e clique duas
  vezes para girar.
- **Dispositivos:** tamanho das fitas, teste de cada zona e liga/desliga. Um
  teclado desligado aqui recebe o comando para voltar às próprias cores.
- **Perfis:** salva e troca as luzes com um clique.
- **Configurações:** língua (português ou inglês), continuar rodando ao fechar, iniciar com o Windows,
  apagar ao bloquear o PC, trocar de efeito sozinho e quadros por segundo.

## Segurança e privacidade

- O ledz não usa os comandos conhecidos que salvam na memória da placa, em
  nenhuma das marcas.
- Atualizações: o ledz pergunta pela versão mais nova ao abrir e a cada 6 horas,
  e nada é instalado sem você clicar. Dá para desligar em Configurações.
- Relatório de problemas: é montado no seu PC, você lê tudo antes, e o ledz não
  o envia. O nome de usuário e o nome do PC são retirados.
- Ao sair pelo menu, o teclado recebe o comando para voltar às próprias cores.
  As luzes da placa podem ficar na última cor até você reiniciar o PC ou abrir
  outro programa de RGB.
- A tela e o som só são lidos enquanto o efeito correspondente está ativo. Nada
  é gravado nem enviado.

As escolhas ficam em `%APPDATA%\ledz`.

## O que ele não faz

Controle de ventoinhas, RGB da memória RAM e da placa de vídeo, integração com
jogos, loja de efeitos e plugins.

## Novidades da versão 2.2.1

- O projeto passou para github.com/zivolabs, e o ledz já procura as atualizações lá.

## Novidades da versão 2.2

- O ledz também fala inglês. Quem já usava continua em português; a língua muda em **Configurações > Idioma**, sem reiniciar.
- A janela cabe em telas pequenas, como as de portáteis com a escala em 150%.
- Os ajustes não se perdem se o PC desligar enquanto são gravados.
- A pergunta para atualizar mostra o número completo das versões.

## Novidades da versão 2.1.1

- O ledz procura versões novas no GitHub.
- **Reportar um problema** abre a página do projeto no GitHub, com o relatório já copiado.

## Novidades da versão 2.1

- Mais placas-mãe, em teste: ASUS Aura, ASRock Polychrome e Gigabyte RGB Fusion 2 mais antigas, todas por USB. Começam desligadas, e nada é enviado antes de você aceitar.
- Placas MSI são reconhecidas, ainda sem controle.
- **Reportar um problema**, em Configurações: junta o que é preciso para entender o erro, mostra tudo e copia.
- As atualizações podem vir da internet, e a janela não trava enquanto baixa.

## Novidades da versão 2.0

- Editar efeitos: em Efeitos, clique em **Editar**, ao lado do nome, para criar a sua versão. Seis paletas prontas ou as suas cores, com prévia na janela e nas luzes de verdade.
- Grupo **Meus**, com os efeitos que você criou. Dá para editar de novo, apagar, marcar como favorito e usar em perfis.
- 15 efeitos novos, criados para o ledz: xadrez, cata-vento, hélice, radar, cobrinha, blocos, cortina, trânsito, cachoeira, brasas, vitral, mercúrio, pétalas, eclipse e onda sonora. Agora são 66.

## Novidades da versão 1.9

- Visual novo: a única cor da janela é a das luzes. As prévias dos efeitos parecem painéis de LEDs, e o menu mostra a cor que as luzes têm naquele momento.
- Botões, caixas de número e listas redesenhados. Configurações e Perfis juntam as opções em grupos.
- Ícone novo: um Z feito de LEDs.
- A lista de efeitos volta ao início quando você muda de filtro.

## Novidades da versão 1.8

- Botão **Contar** em Dispositivos: descobre quantos LEDs há em cada fita com até 9 perguntas de sim ou não. Nada muda antes de você clicar em Salvar.
- O modo de captura usado nos testes já não fica preso quando a janela está minimizada.

## Novidades da versão 1.7.1

- Corrigida uma perda de recursos do Windows: cada tentativa falhada de abrir um aparelho (por exemplo, com outro programa de RGB aberto) deixava um recurso preso para sempre.
- Fechar um aparelho duas vezes já não pode corromper a memória do programa.
- Os efeitos ao som estão 10 vezes mais leves e não criam memória nova (antes eram ~640 KB por segundo).
- A janela reaproveita pincéis e fontes em vez de criar novos a cada desenho.
- Erros inesperados ficam anotados em %LOCALAPPDATA%\ledz\erros.log.

## Novidades da versão 1.7

- 13 efeitos novos, criados para o ledz: duas cores, neon deslizante, pêndulo, arco-íris pulsante, ondulação, meteoros, bola quicando, interferência, vela, synthwave, algodão-doce, natal e medidor de volume. Agora são 51.
- Neve, vaga-lumes, fogos e bolhas ficaram de 1,3 a 6 vezes mais leves, com a mesma aparência.
- Nenhum efeito cria memória nova a cada quadro; o mais pesado usa 0,1% de um núcleo.

## Novidades da versão 1.6

- Perfil automático: em Perfis, escolha um programa e um perfil. Quando o programa abre, as luzes mudam; quando fecha, voltam.
- Apagar à noite, no horário escolhido em Configurações.
- Atalho Ctrl+Alt+L: apaga e acende as luzes de qualquer programa.
- Transição suave de 0,6 s ao trocar de efeito, perfil ou ao apagar.

## Novidades da versão 1.5.1

- Menu do ícone perto do relógio: trocar de perfil e apagar/acender as luzes sem abrir a janela.

## Novidades da versão 1.5

- Atualização sem reinstalar: o ledz procura versões novas ao abrir e a cada 6 horas, mostra uma faixa no topo da janela (ou uma notificação do Windows, com a janela fechada) e atualiza com um clique em **Atualizar**. Em Configurações há a linha **Atualizações** e a opção de desligar a verificação automática.
- O arquivo novo só é aceito se o SHA-256 conferir com o anunciado.

## Novidades da versão 1.4

- Mais leve: rodando escondido, as páginas da janela não existem; ao fechar a janela elas são descartadas e a RAM usada cai de cerca de 48 MB para 8 MB.
- Envio USB sem criar memória nova a cada pacote.
- Layout pelo teclado: Enter escolhe a zona, setas movem (Shift: passo maior), Ctrl+setas mudam o tamanho, R gira.

## Novidades da versão 1.3

- Teclado: Tab passa por todos os controles, Enter e Espaço clicam, setas mudam sliders e listas, F marca o efeito favorito, Ctrl+1 a Ctrl+5 trocam de página e Ctrl+F busca.
- Leitores de tela (como o Narrador) dizem o nome e o estado de cada controle.
- Contraste dos botões roxos corrigido (5,3:1).
- Opção para pausar as prévias animadas da janela.
- Busca e nome de perfil no tema escuro; chaves e estrela mais fáceis de clicar.
- Início com o Windows por tarefa agendada (desde a 1.2.2).

## Novidades da versão 1.2

- Logo nova.
- 18 efeitos novos, todos criados para o ledz: lâmpada de lava, galáxia, pôr do
  sol, tempestade, neve, chuva digital, bolhas, vaga-lumes, fogos de artifício,
  arco-íris diagonal, neon pulsante, sirene, túnel, hiperespaço, batimento,
  tela vibrante, barras de som e pulso do grave. Os que piscam têm a
  velocidade limitada.
- Busca, categorias e favoritos na página Efeitos. Os cartões ocupam a largura
  toda.
- Troca automática de efeito a cada 1, 5, 15 ou 30 minutos.
- Mais leve: os efeitos são calculados cerca de 1,9 vez mais rápido. A página
  Layout aberta caiu de 2,1% para 0,09% do processador. Só os cartões
  visíveis animam, e mais devagar quando a janela está sem foco.
- O ledz percebe na hora quando um aparelho USB é ligado, em vez de verificar
  a cada 5 s.
- Atualização: abrir uma versão nova pergunta se deve substituir a instalada.

## Novidades da versão 1.1

- Instalação com atalhos e desinstalação pelo Windows.
- Cada aparelho tem o seu próprio ritmo: um lento não atrasa os outros.
- A placa só recebe os trechos das fitas que mudaram.
- Botão Testar em cada zona.
- Seis efeitos novos: cometa, vai e vem, espiral, fogo, oceano e confete.
- Opções para inverter a direção e apagar as luzes ao bloquear o PC.
- Correção: desligar o teclado no ledz agora devolve o controle a ele.

## Código e licença

O código está em `src`. Para compilar, rode `build.ps1`, que usa o compilador
que já vem no Windows. O resultado vai para `bin\ledz.exe`.

Licença: GPL-2.0-only, sem garantia. Os protocolos foram conferidos no OpenRGB
(GPL-2.0, https://openrgb.org) e no Wooting RGB SDK (MPL-2.0). Se for
redistribuir, inclua o código e o texto da licença:
https://www.gnu.org/licenses/old-licenses/gpl-2.0.txt

O ledz não tem ligação com SignalRGB, OpenRGB, Gigabyte, ASUS, ASRock, MSI,
Wooting ou Logitech.
