# Arquipélago Perdido · desenho do mod

Mod de conteúdo para **How to Fish** (Dazed Games, Unity 6000.4.4f1, Mono, FishNet).
Adiciona três ilhas novas no padrão das ilhas do jogo, com peixes, armas, upgrades e iscas novas,
modelos 3D próprios (Blender) e sons do Explorar do ElevenLabs.

## Como o jogo é feito (o que o mod precisa respeitar)

| Sistema | Como funciona no jogo | Onde |
|---|---|---|
| Ilhas | cada ilha é uma cena (`Island1..5`, `DevIsland`, `Mini1..5`), carregada **uma por vez** com `LoadSceneAsync(id+1, Additive)` | `IslandManager.ProcessRequest` |
| Troca de ilha online | o servidor muda a SyncVar `_activeIsland` (byte); cada cliente carrega a cena na mudança | `OnlineIslandManager` |
| Chegada numa ilha | gatilho esférico no mar (`IslandSpawner`) em `IslandPositionHolderN`, só no servidor | cena `Game` |
| Progresso | `MaxIslandUnlocked` (SyncVar, começa em 2), liberado por missões de NPC | `NPCQuest.IslandToUnlock` |
| Itens | prefabs em `Resources/Items`, ID de 1 byte; servidor instancia e faz `Spawn` (FishNet) | `GameInfo`, `ItemManager`, `Server.BuyItem` |
| Peixe fisgado | sorteado pelos pesos da **isca** (`BaitInfo._itemWeights`), não pela ilha | `CreatureManager.FindFishForBait` |
| Iscas | lista `GameInfo._allBaits` ordenada por custo; compra por índice | `Server.BuyBait` |
| Upgrades | níveis em arrays por prefab: afiação (`Melee`), munição e aljava (`Attachments`), osso da sorte (`PlayerInventory`), motor (`Boat`); cada loja limita o nível máximo | `*Purchasable` |
| Visual | **uma paleta 32×32** (`Colors`) para tudo: cada face aponta (UV) para um pixel. Materiais `Default`, `Level` (terreno), `WindyDecorations` (folhagem com vento) | shaders `Shader Graphs/*` |
| Áudio | `AudioManager._realClips` (nome → clipe) | `AudioManager` |

## Decisões

1. **Carregador:** BepInEx 5.4.23.5 x64 + Harmony, o mesmo da comunidade (Thunderstore). Entrega como zip que se
   extrai na pasta do jogo.
2. **Online:** todo jogador precisa do mod (como MoreFish/ExpansionKit). Nada de mensagens de rede novas:
   - itens novos viram prefabs registrados no FishNet (`SpawnablePrefabs.AddObject`) na mesma ordem em todos os
     computadores, logo no início; o resto (comprar, pescar, vender, segurar, atirar) usa as RPCs do jogo;
   - a ilha ativa continua sendo a SyncVar `_activeIsland` do jogo, com IDs novos (11, 12, 13);
   - o desbloqueio das ilhas novas deriva do progresso do jogo, que já é sincronizado: Recife com `MaxIslandUnlocked ≥ 3`,
     Geleira com `≥ 4`, Cemitério com `≥ 5`;
   - NPCs novos usam o `NPCManager` do jogo (IDs de NPC 200+).
3. **Ilhas sem cena no build:** quando o jogo pede a cena de uma ilha do mod, um transpiler troca o `LoadSceneAsync`
   por uma rotina que cria uma cena vazia (`SceneManager.CreateScene`) e monta a ilha: terreno e props (modelos
   OBJ do mod), `Island`, `SpawnManager`, lojas, geradores de criaturas, NPCs e ambiente sonoro.
4. **NPCs e lojas:** os NPCs são clonados de uma ilha do jogo carregada uma vez no menu, antes do `Start`
   (só para copiar). As lojas são criadas por código (`ItemPurchasable`, `BaitPurchasable`, `SharpnessPurchasable`…).
5. **Modelos 3D:** feitos por scripts Python no Blender 4.5 (`blender/`), low poly e com faces de cor chapada, UV
   mapeado na paleta do jogo. Assim usam o material do próprio jogo e ficam no mesmo estilo.
6. **Save:** o save do jogo só guarda coisas que o jogo entende (`MaxIsland` continua ≤ 5). Um save feito na ilha do mod
   volta para a ilha 1 se abrir sem o mod.

## Conteúdo

| Ilha (ID) | Tema | Libera com | Peixes novos | Armas | Upgrades e iscas |
|---|---|---|---|---|---|
| Recife Coral (11) | atol tropical, corais, palafita | ilha 3 | Peixe-Papagaio, Baiacu-Coral, Lagosta-Espinhosa (rara) | Tridente de Coral (corpo a corpo), Arpão (dispara arpões) | Isca de Coral, afiação nível extra, osso da sorte nível extra |
| Geleira do Norte (12) | gelo, iglu, pinheiros nevados | ilha 4 | Bacalhau-Glacial, Peixe-Gelo, Enguia-Polar (rara) | Picareta de Gelo, Escopeta Glacial | Isca Congelada, munição nível extra, aljava nível extra |
| Cemitério de Navios (13) | cascos quebrados, névoa, lanternas | ilha 5 | Peixe-Lanterna Abissal, Peixe-Fantasma, Leviatã-Filhote (lendário) | Mosquete Pirata, Cutelo do Capitão | Isca Fantasma, afiação e munição nível máximo, osso da sorte máximo |

Cada ilha tem um NPC com missão (entregar peixes novos → isca ou dinheiro), loja, gerador de criaturas,
gaivotas e ambiente sonoro próprio.
