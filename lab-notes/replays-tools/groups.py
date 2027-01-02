NT,W,D,DI,EC='NotApplied','WrongValue','Damaged','DiffersFromImport','Echo'
HOM=[c for c in cnt[(DI,'Entries.HomographNumber')]]
def erefs(f): # complex form references that were deleted, by what they held
    import why,trace
    r=[]
    for c in cnt[(NT,'LexEntryRef.(deleted)')]:
        x,_=trace.pair(c); st=set()
        for l in parse.res[c][2]:
            m=re.search(r'LexEntryRef\.\(deleted\), (\S+) of',l)
            if m: s=why.refstate(x,m[1]); assert s['comps']==0 and not s['other'],(c,s); st.add(s['types']>0)
        assert len(st)==1,(c,st,'mixed')
        if st=={f}: r.append(c)
    return r
MOVED=[c for c in cnt[(D,'WfiMorphBundle.Form')]]
GROUPS=[
("FLEx deleted a complex form reference that had a type and no components.","Sync takes the type out and leaves an empty reference, as liblcm does. Known kind. The reference in the older commit has a type and no component.",[(NT,'LexEntryRef.(deleted)',erefs(True) or ['-'])]),
("FLEx deleted a complex form reference that says nothing.","It has no type, component or comment in the older commit, so FwLite doesn't show it. FLEx's edit screen takes such references out itself. Known kind.",[(NT,'LexEntryRef.(deleted)',erefs(False) or ['-'])]),
("FLEx deleted a variant reference together with its main entry.","Sync deletes the main entry, and liblcm keeps the variant's reference with its type, as FLEx does when only the main entry is deleted. FwLite doesn't know that the reference went too. This is the limit that #284 names.",[(NT,'LexEntryRef(variant).(deleted)',['a6f833f33eaf'])]),
("FLEx deleted or added a variant reference without a main entry.","It has a type and no main entry in the files. FwLite doesn't show it. Known kind.",[(NT,'LexEntryRef(variant).(deleted)',['120da58da810']),(NT,'LexEntryRef(variant).(created)',None)]),
("New kind: FLEx deleted the main entry of a variant and changed the type of the reference that was left.","Both in one commit, the same edit in both commits. A reference without a main entry isn't in FwLite, so its new type can't come back from there. In the direction that users have, FLEx to FwLite, FLEx's files stay as they were.",[(NT,'LexEntryRef(variant).VariantEntryTypes',None)]),
("FLEx added a pronunciation, which FwLite doesn't support, to an entry with an empty list of them.","The older commit has the empty list. liblcm leaves it out when it saves the entry. Known kind.",[(W,'LexEntry.Pronunciations',None)]),
("FLEx added a part of speech.","FwLite doesn't sync its abbreviation. `CreatePartOfSpeech` fills it in from the name, and the abbreviation in FLEx is another text or missing. Known kind.",[(W,'PartOfSpeech.Abbreviation',None)]),
("FLEx added several parts of speech.","Sync adds them at the end too, in another order among themselves. The list is marked as sorted, so FLEx shows it by name. Known kind.",[(W,'CmPossibilityList.Possibilities',None)]),
("FLEx chose another default font for a writing system.","The font is the only thing that differs in the file. Sync adds the new one, and the old one stays marked as the default. Known kind.",[(W,'(writing system file).special/external-resources',None)]),
("FLEx gave two senses the same new part of speech and one new grammatical info object.","Sync changes the object of one of them and uses it for both. The part of speech is right, or it would be a finding too. Known kind.",[(W,'LexSense.MorphoSyntaxAnalysis',None)]),
("FLEx left an old homograph number on a word without a headword.","The word has no text in the writing system that FLEx numbers by, and no homograph. Such a word has the number 0, and sync corrects it in FLEx. Known kind.",[(DI,'Entries.HomographNumber',HOM),(EC,'Forward, FLEx files',HOM),(D,'LexEntry.HomographNumber',HOM)]),
("FLEx moved a sense that is used in a text to a new entry.","The sense of the word analysis is the one that moved. liblcm copies the old form into the analysis, and adds it to the new entry as an allomorph if that has another form. Known kind.",[(D,'WfiMorphBundle.Form',None),(W,'WfiMorphBundle.Morph',None),(W,'LexEntry.AlternateForms',None),(D,'MoForm(not the lexeme form).(created)',None)]),
("Reversal entries only go from FLEx to FwLite, so far.","In the files a reversal entry was deleted (`Create…`) or added (`delete…`). On the way back sync gives FwLite FLEx's old state again. Known kind.",[(EC,'Backward, CreateReversalEntryChange',None),(EC,'Backward, delete:ReversalEntry',None)]),
("FLEx had an example sentence that is only a space.","The merge turned `xml:space` into `space` in the newer commit, so FLEx reads it as empty. Sync takes the empty text out. Known kind.",[(W,'LexExampleSentence.Example (EmptyVsMissing)',None)]),
("Error in the check: a word lost a lexical relation because the other word was deleted.","liblcm deletes a relation that has one word left, and dates that word. FLEx dated it in this commit too, with no other change in it. The check looks only at the word and what it owns, and a relation is owned by its type. Instead of an entry in the list, `RawComparison` could count the words that a deleted `LexReference` still pointed to as changed.",[(D,'LexEntry.DateModified (nothing else changed)',['7eea47ad5759'])]),
("FLEx deleted a word and added another with the same headword.","A third word with that headword has the number 2 in both commits. Sync numbers homographs one after the other, so liblcm dated it on the way. FLEx dated it in this commit too. Known kind.",[(D,'LexEntry.DateModified (nothing else changed)',['d95016652f26'])]),
]
