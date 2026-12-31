import scen
from scen import *
import xml.etree.ElementTree as E
def dangling(w):
    t = E.parse(w.D('fwh') + '/fw/shared/shared.fwdata').getroot(); o = {r.get('guid') for r in t.iter('rt')}
    return [(r.get('class'), p.tag) for r in t.iter('rt') for p in r for s in p.iter('objsur') if s.get('guid') not in o]
for name, between in (('no sync of ours in between', False), ('synced in between', True)):
    w = W('msa' + str(between), ('new1',)); print(name, '| base', dangling(w))
    w.e('fw', 'subsense g2a g1a'); print('  moved', dangling(w))
    if between: print('  ', w.fw()['fwdata'], dangling(w))
    w.e('fw', 'delsense g1a'); print('  FieldWorks deleted its new parent', dangling(w), w.bad)
    try: w.e('fw', 'delword w2'); print('  FieldWorks alone deletes w2:', w.bad)
    except Error as x: print('  ', str(x)[:300])
    w.bad.clear()
    w.sync('new1'); w.e('new1', 'delword w2'); w.sync('new1')
    try: print('  sync', w.fw())
    except Error as x: print('  sync FAILED', str(x)[:200])
