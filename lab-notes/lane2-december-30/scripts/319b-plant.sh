cd /home/user/wt/msareview/backend/FwLite
F=FwDataMiniLcmBridge/Api/LexEntryMerge.cs
cp $F /tmp/run/319b-orig.cs
plant() { # name, old, new
 python3 - "$F" "$2" "$3" <<'P'
import sys
p,o,n=sys.argv[1:]; s=open(p).read(); assert s.count(o)==1,(o,s.count(o)); open(p,'w').write(s.replace(o,n))
P
 echo "== $1"; /tmp/run/wp2-t.sh 319b-p "FullyQualifiedName~GrammaticalInfoInMergesTests" | grep -aE "error|Failed" | sed 's/.*MiniLcmTests\.//' | cut -c1-150 | head -12
 cp /tmp/run/319b-orig.cs $F
}
plant "words are not taken off their sense" 'if (!hasThatOfItsSense) word.SenseRA = null;' ';'
plant "words do not follow their sense" 'word.MsaRA = now?.MorphoSyntaxAnalysisRA;' ';'
plant "a combined meaning does not give its info" ' ?? now?.MorphoSyntaxAnalysisRA ?? into?.MorphoSyntaxAnalysisRA;' ';'
date
