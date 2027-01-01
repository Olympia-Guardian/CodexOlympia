// Le catalogue de l'application : CodexOlympia seul.
//
// repo.json liste tous les plugins de la maison, y compris ceux qui automatisent
// le jeu. L'application, elle, ne doit proposer que le plugin de
// synchronisation : c'est le seul dont elle ait besoin, et le seul qu'elle
// assume en public. Ce script extrait son entrée dans codex-olympia.json, que
// l'application donne comme adresse de dépôt Dalamud.
//
//   node scripts/catalogue-app.mjs     à relancer après chaque bump de repo.json
import { readFileSync, writeFileSync } from 'node:fs'

const tous = JSON.parse(readFileSync('repo.json', 'utf8'))
const seul = tous.filter((p) => p.InternalName === 'CodexOlympia')
if (seul.length !== 1) throw new Error(`repo.json : ${seul.length} entrée(s) CodexOlympia, une attendue`)
// Dalamud compare ce numéro, lettre pour lettre, à celui du fichier livré, qui a
// toujours quatre nombres : « 3.0.3 » face à « 3.0.3.0 », et plus personne ne
// peut installer le plugin.
for (const p of tous)
  if (!/^\d+(\.\d+){3}$/.test(p.AssemblyVersion))
    throw new Error(`repo.json : ${p.InternalName} ${p.AssemblyVersion}, quatre nombres attendus`)
const livree = readFileSync('CodexOlympia/CodexOlympia.csproj', 'utf8').match(/<Version>([\d.]+)<\/Version>/)[1]
const entiere = [...livree.split('.'), '0', '0', '0'].slice(0, 4).join('.')
if (seul[0].AssemblyVersion !== entiere)
  throw new Error(`repo.json annonce ${seul[0].AssemblyVersion}, le plugin livré est ${entiere}`)
writeFileSync('codex-olympia.json', JSON.stringify(seul, null, 2) + '\n')
console.log(`codex-olympia.json : CodexOlympia ${seul[0].AssemblyVersion}`)
