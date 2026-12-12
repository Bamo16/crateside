"""Step 3 of brief 32: its rules applied to every warp. python classify.py bars.json tempo.json 2 10 16 0.5 out.json
prints the count per label and each warp that is not plain steady at one tempo."""
import json,sys,statistics as st,collections
bars=json.load(open(sys.argv[1],encoding='utf-8'))
tempo={t['title']:t for t in json.load(open(sys.argv[2],encoding='utf-8'))}
T_STEADY=float(sys.argv[3]); T_DRIFT=float(sys.argv[4]); HOLD=int(sys.argv[5]); SHARE=float(sys.argv[6])
STRAIGHT=8; SMOOTH=16
def classify(w):
    b=w['bars']; n=len(b); run_of=[None]*n
    for ri,(s,e) in enumerate(w['runs']):
        for i in range(s,e): run_of[i]=ri
    aud=[i for i in range(n) if not b[i]['silent']] or list(range(n))
    cnt=collections.Counter(run_of[i] for i in aud)
    straight={r for r,c in cnt.items() if c>=STRAIGHT}
    isst=[run_of[i] in straight for i in aud]
    lv=[]
    for k,i in enumerate(aud):
        if isst[k]: lv.append(st.median(b[j]['bpm'] for j in aud if run_of[j]==run_of[i]))
        else:
            lo=max(0,k-SMOOTH//2); hi=min(len(aud),lo+SMOOTH); lo=max(0,hi-SMOOTH)
            lv.append(st.median(b[aud[j]]['bpm'] for j in range(lo,hi)))
    segs=[[0]]
    for k in range(1,len(aud)):
        s=segs[-1]; lo=min(min(lv[j] for j in s),lv[k]); hi=max(max(lv[j] for j in s),lv[k])
        steady=isst[k] and sum(isst[j] for j in s)*2>=len(s)
        if (hi/lo-1)*100>=(T_STEADY if steady else T_DRIFT): segs.append([k])
        else: s.append(k)
    secs=[]
    for s in segs:
        if len(s)<HOLD: continue
        m=st.median(lv[j] for j in s); stdy=sum(isst[j] for j in s)*2>=len(s)
        secs.append([m,len(s),stdy,min(lv[j] for j in s)/1.01,max(lv[j] for j in s)*1.01])
    tempos=[]
    for m,nb,stdy,lo,hi in sorted(secs,key=lambda x:-x[1]):
        # the same tempo again (a chorus after a bridge): each median inside the other's range
        g=next((t for t in tempos if t[3]<=m<=t[4] and lo<=t[0]<=hi),None)
        if g: g[1]+=nb
        else: tempos.append([m,nb,stdy,lo,hi])
    minor=[(len(s),round(st.median(lv[j] for j in s),1)) for s in segs if len(s)<HOLD and len(s)>=4]
    driftshare=1-sum(isst)/len(aud)
    # longest drifting stretch that is not a ramp
    part=0; cur=[]
    for k in range(len(aud)+1):
        if k<len(aud) and not isst[k]: cur.append(k); continue
        if len(cur)>=HOLD:
            q=[240*4/sum(240/b[aud[j]]['bpm'] for j in cur[x:x+4]) for x in range(0,len(cur)-3,4)]
            if (max(q)-min(q))/st.median(q)*100<T_DRIFT: part=max(part,len(cur))
        cur=[]
    played='drifts' if driftshare>=SHARE else ('part drifts' if part else 'steady')
    return dict(n=len(tempos),played=played,tempos=[(round(t[0],2),t[1]) for t in tempos],minor=minor,driftshare=round(driftshare,2),part=part,aud=len(aud))
res={}
for w in bars:
    if 'error' in w: continue
    res[w['title']]=classify(w)
json.dump(res,open(sys.argv[7],'w',encoding='utf-8'))
c=collections.Counter((v['played'],min(v['n'],2)) for v in res.values())
for k,v in sorted(c.items()): print(v,k)
for k,v in sorted(res.items()):
    if v['n']>1 or v['played']!='steady' and v['played']!='drifts' or v['minor'] and v['played']=='steady' or (v['played']=='drifts' and tempo[k]['shape']!='Drifting') or (v['played']=='steady' and tempo[k]['shape']!='Steady'):
        print(f"  {tempo[k]['shape']:12} {k[:44]:44} {v['played']:11} tempos{v['tempos']} drift{v['driftshare']} part{v['part']} minor{v['minor']}")
