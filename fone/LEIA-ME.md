# Página do telefone

- `pagina.html`: a página e o montador do PC em 3D. `ingles.json`: os textos em inglês.
- `gerar.py`: traduz os efeitos de `src/Effects.cs` e grava `pronto/`. Corra-o depois de
  mudar um efeito ou algo nesta pasta (só precisa de Python).
- `modelos/`: as peças, feitas no Blender por código. `pecas.py` e `comprimir.py` só são
  precisos para mudar um modelo. `python pecas.py 32 id,id` refaz só essas peças, e
  `comprimir.py` junta-as às outras. `pesquisa.md`: medidas das caixas e placas de marca.
- `android/`: a aplicação do Android, que abre a mesma página. `montar.sh` grava
  `pronto/ledz.apk`. **A que está aqui é de teste:** antes de publicar, monte com a chave
  definitiva, que nunca vai para o repositório.
- `pronto/`: o que o `build.ps1` põe dentro do `ledz.exe`.

Os modelos foram feitos para o ledz. Marcas e nomes de peças são dos seus donos.

De terceiros: three.js r128 (`three.min.js`, licença MIT, Copyright 2010-2021 Three.js
Authors) e a letra Barlow (`letra.woff2`, SIL Open Font License, em `letra-LICENSE.txt`).
