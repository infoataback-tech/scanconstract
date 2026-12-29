import cv2,numpy as np,glob
g=cv2.imread(glob.glob('img/r-*.png')[0],0)[2195:2270,1150:1420]
g=cv2.resize(g,None,fx=6,fy=6,interpolation=cv2.INTER_CUBIC)
t,b=cv2.threshold(g,0,1,cv2.THRESH_BINARY_INV+cv2.THRESH_OTSU);n,l,s,_=cv2.connectedComponentsWithStats(b)
c=sorted([(s[i][0],i) for i in range(1,n) if s[i][4]>600 and s[i][1]>5 and s[i][1]+s[i][3]<430]);print([tuple(int(v) for v in s[i]) for _,i in c])
for k,j in (('2a',3),('2b',6),('2c',8),('9',9)):
    i=c[j][1];x,y,w,h=s[i][:4];cv2.imwrite(f'fonts/{k}.png',255-255*(l[y:y+h,x:x+w]==i).astype(np.uint8))
