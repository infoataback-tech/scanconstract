import numpy as np,time
from sklearn.neural_network import MLPClassifier
D=[np.load(f'tr{i}.npz') for i in range(4)]
X=np.concatenate([d['X'] for d in D]).reshape(-1,400).astype(np.float32)/255;Y=np.concatenate([d['Y'] for d in D])
n=len(X)-13000;print(X.shape)
m=MLPClassifier((96,),batch_size=256,max_iter=14,alpha=1e-3,random_state=1);t=time.time();m.fit(X[:n],Y[:n])
p=m.predict(X[n:]);y=Y[n:];print('acc',(p==y).mean(),time.time()-t)
bad={}
for a,b in zip(y[p!=y],p[p!=y]): bad[(int(a),int(b))]=bad.get((int(a),int(b)),0)+1
print(bad)
with open('digits.bin','wb') as f:
    for a in (m.coefs_[0],m.intercepts_[0],m.coefs_[1],m.intercepts_[1]): f.write(a.astype('<f4').tobytes())
