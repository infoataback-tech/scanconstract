import sys,numpy as np,random
from synth import *
sd=int(sys.argv[1]);random.seed(sd);np.random.seed(sd);X=[];Y=[];bad=0;pick=[f for f in FONTS]+[f for f in FONTS if 'NAZ' in f[0] or 'MSS' in f[0]]*4
if sd==0: print([(f[0].split('/')[-1],len(f[1])) for f in FONTS])
for _ in range(4000):
    g,s=sample(random,random.choice(pick)); r=feats(g,s)
    if r is None: bad+=1;continue
    X+=r;Y+=s
np.savez_compressed(f'tr{sd}.npz',X=(np.array(X)*255).astype(np.uint8),Y=Y);print('bad',bad)
