Translation sources of PocketTopo 2.001

en.txt     - numbered list of English texts (code: L/L.T/Note.L/Local, then the .resx forms)
xx.txt     - translations: number TAB text (de fr es pt it sk cs hu)
texts.json - output of extract.py (texts from the code and from the forms)
generate.py - creates PocketTopo/Languages/lang-xx.txt and PocketTopo.*.xx.resx (PC forms)

To fix a translation: change the line in xx.txt and run
    python -X utf8 generate.py
New texts in the code: python -X utf8 extract.py texts.json, extend en.txt and xx.txt
(the numbers must match), then run generate.py.
Spaces and \n at the start and end of a text are taken from the English version.
Polish (pl) and English (en) are written directly in the code: L("Polish", "English").
