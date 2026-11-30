import sys
import common, lore1, lore2, lore3, saga, prologues, eras, figures2, dynasties, legends, chains, folktales, arcs, scenes, companions, legendkinds, myths, books
import letters
common.write(sys.argv[1])
books.write(sys.argv[1])
print(len(common.LORE), len(common.SAGA), len(common.PRO), len(common.QUESTS), len(common.CHAINS), len(common.ERAS), len(common.ENC), len(common.STORIES), len(common.LEGENDS), len(books.BOOKS), len(books.SETS))
