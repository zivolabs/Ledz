# ledz

Sincroniza as luzes RGB do PC, no estilo do SignalRGB, mas leve. É um só
programa para Windows, sem conta e sem driver.

**[Baixar o ledz](https://github.com/zivolabs/ledz/releases/latest/download/ledz.exe)** · [Todas as versões](https://github.com/zivolabs/ledz/releases) · [Reportar um problema](https://github.com/zivolabs/ledz/issues) · [English](README.md)

![A página Efeitos do ledz, com a lista de efeitos e os ajustes](imagens/efeitos.png)

## O que ele faz

- **66 efeitos**, dos básicos aos que acompanham a tela ou o som do PC.
- **Editor de efeitos:** mude o movimento, o tamanho, a direção e as cores, e
  guarde a sua versão.
- **Layout:** ponha cada fita onde ela está no seu PC, e o efeito passa por
  todas como se fossem um painel só.
- **Perfis** que mudam sozinhos quando um programa abre.
- **Leve:** cerca de 22 MB de memória e até 0,1% do processador com a janela
  aberta, medidos no PC de quem o criou.
- Em **português e inglês**.

![O editor de efeitos](imagens/editor.png)

![A página Layout](imagens/layout.png)

## Funciona com o meu PC?

Esta é uma versão beta, e só dois aparelhos foram testados de verdade.

| Aparelho | Situação |
|---|---|
| Placas Gigabyte com o chip IT5711 | **Testado** na B850 AORUS ELITE WIFI7 |
| Teclado Wooting 80HE | **Testado** |
| Placas Gigabyte mais antigas com RGB Fusion 2 por USB | Em teste |
| Placas ASUS com Aura por USB | Em teste |
| Placas ASRock com Polychrome por USB | Em teste |
| Placas MSI com Mystic Light por USB | Só reconhecidas, sem controle |

**Em teste** quer dizer que os comandos foram conferidos no código do OpenRGB e
em placas simuladas, mas ainda ninguém confirmou numa placa de verdade. Elas
começam desligadas, e o ledz só envia alguma coisa depois de você ligar a chave
em Dispositivos e aceitar o aviso.

Se a sua placa funcionar, ou não, conte em **Configurações > Reportar um
problema**. É assim que ela passa a "testada".

O ledz não controla ventoinhas, memória RAM nem placa de vídeo. Placas em que as
luzes não passam pelo USB também não funcionam.

## Como instalar

1. Baixe o `ledz.exe` e abra. Precisa do Windows 10 ou 11.
2. O Windows pode avisar que não conhece o programa, porque o ledz não tem
   assinatura digital. Se quiser continuar, clique em **Mais
   informações** e **Executar assim mesmo**. Se preferir, leia o código e
   compile você mesmo.
3. Feche o SignalRGB, o OpenRGB ou o programa de luzes da sua placa.
4. Clique em **Instalar no PC** para criar os atalhos. Não precisa de
   administrador.

Na primeira vez, o ledz abre na língua do Windows. Dá para trocar em
**Configurações > Idioma**.

O [LEIA-ME](LEIA-ME.md) explica cada página e as novidades de cada versão.

## Segurança e privacidade

- O ledz não usa os comandos conhecidos que gravam na memória da placa.
- Ele só usa a internet para ver se há uma versão nova aqui no GitHub. Nada é
  instalado sem você clicar, e dá para desligar em Configurações.
- O relatório de problemas é montado no seu PC, você lê tudo antes, e o ledz não
  o envia. O que você colar aqui no GitHub fica público.
- A tela e o som só são lidos com um efeito que precisa deles. Nada é gravado
  nem enviado.

## Compilar

O Windows já traz o compilador. Na pasta do projeto, rode no PowerShell:

```powershell
.\build.ps1
```

O resultado fica em `bin\ledz.exe`.

## Licença

Copyright (C) 2026 Zivo Labs

GPL-2.0-only, sem garantia: veja [LICENSE](LICENSE). Os protocolos foram
conferidos no [OpenRGB](https://openrgb.org) (GPL-2.0) e no Wooting RGB SDK
(MPL-2.0).

O ledz não tem ligação com SignalRGB, OpenRGB, Gigabyte, ASUS, ASRock, MSI ou
Wooting.
