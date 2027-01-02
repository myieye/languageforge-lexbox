# Long runs on b98709548, January 1 to 2

4,500 Twins plans (seeds 200000-204499) and 1,200 random LibLCM plans (200000-201199). What is left after shortening, not judged:

## Crash: Import: InvalidCastException in unknown, 1 times

```
in untidy
text MoMorphType11.Abbreviation es-419 ba
complex LexEntry48 of LexSense45
lite text LexSense45.Gloss es-419 none
sync
lite text LexEntry48.Comment en ba
sync
variant LexEntry50 of LexEntry38 none
variant LexEntry48 of LexSense45 LexEntryType9
sync
lite move LexSense7 to LexEntry48
sync
lite word w1 ab
variant LexEntry50 of LexSense45 none
sync
text MoMorphType13.Abbreviation en ba
sync
lite text LexEntry48.LiteralMeaning fr none
sync
variant LexEntry48 of LexEntry22 LexEntryType9
lite delete LexSense46
variant LexEntry4 of LexEntry53 LexEntryType11
sync
=> 
no findings
```

## CountMismatch: FwLite (reported changes, made none), 1 times

```
in full
lite delete LexEntry12
text LexEntryRef6.Summary en a
sync
=> CountMismatch: FwLite (reported changes, made none) x1
at sync 1
```

## Crash: Import: InvalidCastException in unknown, 1 times

```
in untidy
text LexEntryType7.Name en b
sync
text LexEntryType7.Name en a
text LexEntryType4.Name en Ab
text CmTranslation9.Translation es-419 ab
sync
text LexEntryType6.Name en ba
text LexEntryType4.Name en ab
sync
text LexEntryType4.Name en none
text LexEntryType2.Name en none
text LexEntryType2.Name fr b
text LexEntryType8.Name es-419 ab
text LexEntryType5.Name en b
text LexEntryType4.Name es-419 a
text LexEntryType8.Name fr b
sync
variant LexEntry2 of LexEntry26 none
text LexEntryType2.Name en b
sync
text LexEntryType4.Name fr Ab
text LexEntryType3.Name en ab
text CmTranslation2.Translation en a
text LexEntryType2.Name fr Ab
variant LexEntry26 of LexEntry4 LexEntryType10
variant LexEntry49 of LexEntry5 none
variant LexEntry54 of LexEntry5 LexEntryType8
text LexEntryType8.Name en abc
text LexEntryType8.Name fr a
text LexEntryType11.Name es-419 ab
text LexEntryType8.Name fr none
text CmTranslation13.Translation en Ab
text LexEntryType5.Name es-419 abc
text LexEntryType5.Name en ab
text LexEntryType6.Name fr b
text LexEntryType8.Name es-419 b
variant LexEntry5 of LexEntry50 LexEntryType8
sync
=> 
no findings
```

## DiffersFromImport: Entries.ComplexForms.ComplexFormHeadword + DiffersFromImport: Entries.ComplexForms.ComponentHeadword + DiffersFromImport: Entries.Components.

```
in untidy
ws hide qaa-x-alpha vernacular ab
sync
=> DiffersFromImport: Entries.ComplexForms.ComplexFormHeadword x4, DiffersFromImport: Entries.ComplexForms.ComponentHeadword x4, DiffersFromImport: Entries.Components.ComplexFormHeadword x4, DiffersFr
at sync 1
```

## SidesDiffer: Entries.ComplexForms.ComplexFormHeadword + SidesDiffer: Entries.ComplexForms.ComponentHeadword + SidesDiffer: Entries.Components.ComplexFormHeadwor

```
in full
ws show pt vernacular ab
ws first pt vernacular cd
ws hide qaa-x-alpha vernacular ab
sync
=> SidesDiffer: Entries.Components.ComplexFormHeadword x11, SidesDiffer: Entries.Components.ComponentHeadword x11, SidesDiffer: Entries.ComplexForms.ComplexFormHeadword x11, SidesDiffer: Entries.Compl
at sync 1
```

## Crash: Sync: InvalidCastException in unknown, 1 times

```
in untidy
variant LexEntry52 of LexEntry32 LexEntryType10
variant LexEntry48 of LexSense45 LexEntryType10
sync
=> Crash: Sync: InvalidCastException in unknown x1
at sync 1
System.InvalidCastException: Unable to cast object of type 'System.String' to type 'System.Byte[]'.
```

## RejectedByFlex: Edit in FieldWorks: LexEntry.(custom field) refers to something that is gone + RejectedByFlex: Edit in FieldWorks: LexExampleSentence.(custom fi

```
in full
merge CmCustomItem2 into CmCustomItem1
sync
=> RejectedByFlex: Edit in FieldWorks: MoAffixProcess.(custom field) refers to something that is gone x1, RejectedByFlex: Edit in FieldWorks: LexSense.(custom field) refers to something that is gone x
before the sync
MoAffixProcess.(custom field) of MoAffixProcess1, CmCustomItem CmCustomItem2, which was in MoAffixProcess.(custom field) MoAffixProcess1, MoAffixProcess.(custom field) MoAffixProcess1, LexSense.(custo
LexSense.(custom field) of LexSense8, CmCustomItem CmCustomItem2, which was in MoAffixProcess.(custom field) MoAffixProcess1, MoAffixProcess.(custom field) MoAffixProcess1, LexSense.(custom field) Lex
MoStemAllomorph.(custom field) of MoStemAllomorph5, CmCustomItem CmCustomItem2, which was in MoAffixProcess.(custom field) MoAffixProcess1, MoAffixProcess.(custom field) MoAffixProcess1, LexSense.(cus
LexEntry.(custom field) of LexEntry8, CmCustomItem CmCustomItem2, which was in MoAffixProcess.(custom field) MoAffixProcess1, MoAffixProcess.(custom field) MoAffixProcess1, LexSense.(custom field) Lex
LexExampleSentence.(custom field) of LexExampleSentence1, CmCustomItem CmCustomItem2, which was in MoAffixProcess.(custom field) MoAffixProcess1, MoAffixProcess.(custom field) MoAffixProcess1, LexSens
MoAffixAllomorph.(custom field) of MoAffixAllomorph6, CmCustomItem CmCustomItem2, which was in MoAffixProcess.(custom field) MoAffixProcess1, MoAffixProcess.(custom field) MoAffixProcess1, LexSense.(c
```

## TwinsDiffer: together: Entries.HomographNumber

```
add e4
add e5, lexeme seh a
set citation seh of e4 to zwj
add e8, lexeme seh zwj
merge e8 into e5
put t2 on e5 & set lexeme seh of e5 to none
=> TwinsDiffer: together: Entries.HomographNumber x2
```

## TwinsDiffer: together: Entries.Senses.ExampleSentences.Translations.Text

```
add e6, sense s4
add x4 to s4
set translation en of x4 to ba
add l101 to x4
delete l4
set translation en of x4 to a & add l102 to x4, text pt abc
set translation en of x4 to Ab & set translation en of x4 to none
=> TwinsDiffer: together: Entries.Senses.ExampleSentences.Translations.Text x1
```

## EditNotSaved: move s in FieldWorks: e varianthidden (missing)

```
add e4
add e5, sense s4, sense s5
variant e4 of s4
move s4 to e4
merge e5 into e4, combine s4 s5
move s5 to e4
=> EditNotSaved: move s in FieldWorks: e varianthidden (missing) x1, EditNotSaved: move s in FieldWorks: e variantof (changed) x1, EditNotSaved: move s in FieldWorks: e varianttypes (missing) x1
e4 varianthidden s4: expected 'False', found ''
e4 variantof: expected 's4', found ''
e4 varianttypes s4: expected '3942addb-99fd-43e9-ab7d-99025ceb0d4e', found ''
```

## TwinsDiffer: find: the order, by relevance

```
ws move seh Vernacular
add e5, lexeme seh b
add e6, lexeme seh ab
add s4 to e5, gloss en a
allomorph seh Ab on e5
find a, by relevance
=> TwinsDiffer: find: the order, by relevance x1
```

## TwinsDiffer: move s: Entries.Components.ComponentEntryId

```
add e4
add e5
add e7, sense s4
link s4 to e5
move s4 to e5
link e4 to e5
move s4 to e7
=> TwinsDiffer: move s: Entries.Components.ComponentEntryId x2, TwinsDiffer: move s: Entries.Components.ComponentSenseId x2
```

## TwinsDiffer: merge e combined: Entries.Senses.Pictures (order)

```
add e4, sense s4, sense s5
add e5, sense s6
add c4 to s6
merge e5 into e4, combine s6 s4
add c8 to s5
add e6, sense s7
merge e6 into e4, combine s5 s7, combine s4 s7
=> TwinsDiffer: merge e combined: Entries.Senses.Pictures (order) x1
```

## TwinsDiffer: together: Entries.ComplexFormTypes (order)

```
add e4
add e5
add e6
add e7
link e6 to e4
put t1 on e4
link e7 to e5
merge e4 into e5
put t2 on e5 & put t2 on e5
=> TwinsDiffer: together: Entries.ComplexFormTypes (order) x1
```
