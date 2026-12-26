# Como o MacFiles funciona

Explorador de arquivos para Windows com o visual do MacBar e do MacSnap. A meta é ficar no lugar do Explorer em todo lugar possível, inclusive nas janelas de Abrir e Salvar dos outros programas. C# e WPF, sem bibliotecas de terceiros.

## Como funciona

- **Lista** (`FileView.cs`): desenhada à mão, só com o que está na tela. Cinco visualizações (`ViewMode`); só Detalhes tem cabeçalho e colunas.
- **Pastas** (`Folder.cs`, `Tab.cs`): lidas fora da tela; as 40 últimas aparecem na hora e são conferidas em seguida. Ícones e miniaturas (`Pictures.cs`) vêm depois e nunca atrasam a lista. Arquivos só da nuvem não são baixados.
- **Abrir e Salvar** (`Dialogs.cs`, `Picker.cs`): a janela do Windows continua aberta, transparente, e recebe o caminho escolhido na nossa. Nada é injetado nos programas.
- **Janelas do Explorer** (`Explorer.cs`): Win+E, pastas abertas por outros programas e "mostrar na pasta". A janela `CabinetWClass` nasce transparente, diz a pasta e o arquivo escolhido, e é fechada. A que o Windows 11 deixa pronta para o Win+E também fica transparente. Lixeira, Painel de Controle, zip e bibliotecas voltam a aparecer no Explorer. `explorer.exe pasta` sempre passa por aqui: ele ignora o registro.
- **Abrir pastas direto** (`FolderLink.cs`): os outros pedidos de abrir pasta ou disco vêm pelo registro da pessoa (`HKCU\Software\Classes\Directory` e `Drive`, verbo `open`), sem abrir o Explorer: cerca de 140 ms no ensaio. Liga e desliga nos Ajustes ou com `--ligar-pastas` e `--desligar-pastas`; desligar devolve o que havia. O instalador passa o registro para a cópia instalada, e a remoção o devolve.
- **MacBar** (`MacBar.cs`): com ele aberto, o botão direito ganha "Manter no Dock" (canal `MacBar.Dock`). Do lado dele, `FileManager.cs` abre pastas aqui e junta nossas janelas no ícone do Explorador, e `DockDoor.cs` recebe o que fixar. Precisa do MacBar 1.18.0. `MacBar.Find` o procura na pasta escolhida nos Ajustes, no programa aberto, no registro do instalador e na pasta padrão.
- **Botão direito** (`ShellMenu.cs`): as opções do Windows e dos outros programas entram no meio das nossas, lidas em uma linha separada. Se demorarem mais de 250 ms, o menu abre e elas chegam depois.
- **Grupos**: o padrão fica nos Ajustes e cada pasta pode ter o seu (`FolderGroups`).
- **Barra lateral** (`Places.cs`): Favoritos, Galeria, Fixados, Recentes, Nuvem e Locais. Os fixados são nossos; na primeira vez vêm do Acesso rápido. O topo dela fica na faixa que arrasta a janela: item novo ali precisa de `SetIsHitTestVisibleInChrome`.
- **Zips** (`Zips.cs`, `Working.cs`): `C:\x.zip\pasta` é um caminho como outro, só leitura. Não usa o Explorer, que perde o .zip quando o WinRAR é o dono. Extrai ao lado, em `.macfiles-*`, e só então põe no lugar. Cópias para abrir ou arrastar ficam em `%TEMP%\MacFiles` por dois dias. Falta: zip com senha, rar e 7z, e mudar um zip por dentro.
- **Movimento** (`Motion.cs` e o trecho "Itens que mudam de lugar" em `FileView.cs`): compara onde cada item estava e está; só anima o que aparece na tela.
- **Idiomas** (`idiomas`): no código os textos ficam em português, dentro de `Tr(...)`; cada `código.txt` tem uma tradução. O app segue a língua das telas do Windows, e a escolha da pessoa fica em `lingua.txt` (o `idioma.txt` das versões até a 0.3.0 é ignorado). Texto novo ou mudado: pôr nos arquivos completos de `idiomas` (as variantes pt-PT, en-GB, es-MX, fr-CA, ca-valencia e sr-Cyrl-BA só trazem o que muda da língua de base) e rodar `node idiomas/conferir.mjs`. Para ver o que não coube em uma língua: `--teste pasta --passos textos outra-pasta`, com o código dela em `pasta\lingua.txt`. Para uma língua nova: o arquivo e uma linha em `Lang.All`. As que se escrevem da direita para a esquerda (`Lang.IsRtl`) espelham a janela pelo `FlowDirection`; em `FileView`, que é desenhado à mão, `Write` e `Paint` desviram os textos e as imagens.
- **Ajustes** (`SettingsWindow.cs`): a engrenagem ou Ctrl+vírgula.
- **Copiar, mover, lixeira** (`ShellApi.cs`): o motor do próprio Windows, com o progresso e as perguntas dele.
- **Residente** (`Program.cs`): o app fica aberto com uma janela de reserva pronta (`Browser.Prepare`).

## Limites conhecidos

- Programas abertos como administrador ficam com a janela do Windows.
- Se o programa acrescentou campos próprios à janela (como a codificação no Bloco de Notas), ela também fica a do Windows.
- Se o MacFiles for encerrado à força, as janelas que ele deixou transparentes (um diálogo aberto, ou a que o Windows guarda para o Win+E) seguem invisíveis até ele abrir de novo.
- Trocar a janela do Explorer é mais lento que o próprio Explorer, porque é preciso esperar ele abrir para saber a pasta. Pasta com 10 mil arquivos: 807 a 830 ms, contra 326 e 672 ms. Win+E: 151 a 402 ms, contra 66 e 191 ms. Aberto direto, o MacFiles leva 161 a 212 ms.

## Plano

1. **Feito:** janela, guias, busca, uso dos discos, espiada com Espaço, operações, troca de Abrir e Salvar e das janelas do Explorer.
2. **Feito:** abrir pastas direto pelo registro e a integração com o MacBar. O Win+E continua interceptado: versões novas do Windows ignoram a troca dele pelo registro (files-community/Files, issue 19192).
3. **Dia a dia:** lixeira, rede, celular (MTP), desfazer, colunas do Mac, dois painéis, etiquetas.
4. **Lançamento:** instalador e atualização assinada feitos (`instalador`, `Updater.cs`, `publicar.md`). Traduções feitas. Falta a página no site.

O que foi visto no [Files](https://github.com/files-community/Files) (MIT) serviu só de referência; nenhum código foi copiado.

## Testar

```powershell
dotnet build MacFiles.csproj -c Release
bin\Release\MacFiles.exe --teste C:\alguma\pasta --passos operar
```

`--teste` usa ajustes à parte e só troca os diálogos do programa `prova` e as janelas do Explorer em pastas dentro da de teste (o Win+E também é trocado enquanto o teste roda). Outros passos (`foto`, `abas`, `escolher`, `medir`, `clique`, `roda`, `agrupar`, `menu`, `ajustes`) estão em `Trials.cs`. `--sair` encerra o app aberto.
