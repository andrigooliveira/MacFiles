# Lancar uma versao do MacFiles

So com o ok do usuario. Comandos comuns, um por vez, sem .ps1 (o Kaspersky ja acusou um do LanDrop). `$o` e uma pasta vazia, com `/` nos caminhos.

1. Mudar `<Version>` em `MacFiles.csproj` e rodar `dotnet run --project testes`.
2. `dotnet publish MacFiles.csproj -c Release --no-self-contained -p:DebugType=none -p:OutDir=$o/bin/ -p:IntermediateOutputPath=$o/obj/ -o $o/app`
3. `dotnet build instalador/Instalador.csproj -c Release -p:Version=X.Y.Z -p:BaseIntermediateOutputPath=$o/obj1/ -p:OutDir=$o/desinstalar/`
4. `node notas/pacote.mjs $o X.Y.Z "Notas." $o/desinstalar/Desinstalar.exe <pasta do projeto>`: poe LICENSE, Desinstalar.exe e arquivos.txt no pacote, faz o zip e assina o versao.json.
5. Instalador: o comando do passo 3 com `-p:Pacote=$o/MacFiles.zip`, `obj2/` e `-p:OutDir=$o/instalar/`.
6. Provar: versao anterior com `--teste <pasta>` e `MACFILES_ATUALIZAR_DE=http://127.0.0.1:porta/`, servindo `latest/download/versao.json` e `download/vX.Y.Z/MacFiles.zip`.
7. Release `vX.Y.Z` com `MacFiles-Instalador.exe`, `MacFiles.zip` e `versao.json`. Os nomes nao podem mudar.

Rodar o app com `--teste <pasta>` nunca toca nos ajustes nem nas janelas de verdade.
`atualizacoes.pem` nunca vai para o git nem e recriado.
