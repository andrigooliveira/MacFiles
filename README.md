<p align="center"><img src="assets/logo.svg" width="112" alt="Logo do MacFiles"></p>

# MacFiles

Explorador de arquivos para Windows com o jeito do Mac. Ele entra no lugar das janelas do Explorer e também das janelas de Abrir e Salvar dos outros programas. Sem conta, sem nuvem e com o código todo aqui.

Feito para uso pessoal, em C# e WPF, com o visual do [MacBar](https://github.com/andrigooliveira/MacBar) e do [MacSnap](https://github.com/andrigooliveira/MacSnap). Esta é uma das primeiras versões: ainda faltam coisas.

## O que faz

- **No lugar do Explorer:** Win+E, pastas abertas por outros programas e "mostrar na pasta" abrem no MacFiles.
- **Abrir e Salvar:** as janelas de escolher arquivo dos outros programas também viram a do MacFiles.
- **Guias**, busca nas subpastas, cinco visualizações (ícones, detalhes, compacta, lado a lado e conteúdo), ordem e grupos por nome, data, tipo ou tamanho.
- **Barra lateral** com a galeria, as pastas que você fixar, os recentes, as nuvens e os discos, com o espaço usado.
- **Discos e seleção:** cada disco mostra o que está usado e o que está disponível, e a barra de baixo soma o tamanho do que você selecionar, pastas incluídas.
- **Fixar arrastando:** solte uma pasta em Fixados, e arraste para mudar a ordem.
- **Zips** abrem como pastas, e dá para extrair tudo ou só o que você arrastar para fora.
- **Animações** quando arquivos entram, saem ou mudam de lugar, com opção de desligar.
- **Botão direito** com as opções do Windows e dos seus programas, junto das do MacFiles.
- **Espiar** um arquivo com a barra de espaço.
- **88 idiomas:** são todos os que o Windows 11 usa nas telas dele. O MacFiles abre no idioma do Windows, e dá para escolher outro em Ajustes → Geral. Em árabe, hebraico, persa, urdu e uigur a janela inteira fica da direita para a esquerda. As traduções não foram revisadas por falantes nativos: se algo soar estranho, abra uma issue.
- **Com o MacBar aberto**, pastas e programas vão para o Dock pelo botão direito. Precisa de um MacBar mais novo que o 1.17.0.

| Atalho | O que faz |
|---|---|
| `Ctrl+T`, `Ctrl+W` | Nova guia, fechar guia |
| `Espaço` | Espiar o arquivo |
| `Ctrl+roda do mouse` | Tamanho dos ícones, até virar detalhes |
| `Ctrl+F`, `Ctrl+L` | Buscar, digitar um caminho |
| `Ctrl+,` | Ajustes, com todos os outros atalhos |

## Instalar

Baixe o [MacFiles-Instalador.exe](https://github.com/andrigooliveira/MacFiles/releases/latest/download/MacFiles-Instalador.exe) e abra. Ele não tem assinatura digital, então o Windows pode avisar que o editor é desconhecido. Se faltar o .NET 11, ele o baixa da Microsoft. O MacFiles fica na sua conta e não pede administrador; só o .NET pede.

Para as pastas abrirem mais rápido, ligue **Ajustes → No lugar do Explorer → Abrir pastas e discos no MacFiles**. Para remover, use **Aplicativos instalados** no Windows: as pastas voltam para o Explorer. Os ajustes ficam em `%USERPROFILE%\.macfiles`, e a remoção pergunta se deve apagá-los.

O MacFiles procura uma versão nova no GitHub a cada seis horas e se atualiza quando nenhuma janela dele está aberta. Dá para desligar isso em Ajustes → Sobre.

## Segurança

- **Nada sai do computador.** A única ligação é a consulta ao GitHub por versão nova. Não há estatística de uso.
- **A atualização é assinada.** O MacFiles só instala um pacote assinado com uma chave que não fica no GitHub.
- **Nada é injetado nos outros programas**, e ele não lê o teclado deles.

## Limites conhecidos

- Programas abertos como administrador ficam com as janelas do Windows. Lixeira e Painel de Controle continuam no Explorer.
- Se o programa pôs campos próprios na janela de Abrir ou Salvar, ela também fica a do Windows.
- Se o MacFiles for encerrado à força, uma janela que ele tinha escondido só volta quando ele abrir de novo.

## Compilar

Com o [SDK do .NET 11](https://dotnet.microsoft.com/download), sem bibliotecas de terceiros:

```powershell
dotnet build MacFiles.csproj -c Release
```

Para experimentar sem mexer nos seus ajustes nem nas janelas dos outros programas:

```powershell
bin\Release\MacFiles.exe --teste C:\alguma\pasta
```

Como ele funciona por dentro está em [notas/arquitetura.md](notas/arquitetura.md). Quem fizer a própria versão cria uma chave e põe a parte pública, que o comando mostra, em `Updater.cs`:

```powershell
dotnet run -c Release --project testes -- chave atualizacoes.pem
```

## Licença

[MIT](LICENSE).
