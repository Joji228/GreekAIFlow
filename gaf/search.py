"""Typo and spelling fixes by search, with no dictionary.

The language model spells out the words that may have been meant, at most one slip away from what was typed
(missing, extra, swapped or wrong-key letter, sound-alike letters such as ο/ω and ι/η/ει, accents), and keeps the
one that reads best together with the rest of the sentence. No training of its own: any character model that
gaf.model loads will do. A prototype: the app does not use it yet.

    python -m gaf.search trunk.pt [--margin 1] [--limit 100] [--set test_typo]
"""
import argparse, json, random
from pathlib import Path
import numpy as np
import torch
from gaf.model import load

lm = V = I = None

def use(path):
    global lm, V, I
    lm, V = load(path); I = V.index

P='.,;:!?«»()"\'…-·[]'
LET="αβγδεζηθικλμνξοπρσςτυφχψω"
ACC={"α":"ά","ε":"έ","η":"ή","ι":"ί","ο":"ό","υ":"ύ","ω":"ώ"}; ACC.update({k.upper():v.upper() for k,v in ACC.items()})
UN={v:k for k,v in ACC.items()}
def variants(c):
    b=UN.get(c,c)
    return [b,ACC[b]] if b in ACC else [c]
SOUND=[("ο","ω"),("ω","ο"),("ι","η"),("η","ι"),("ι","ει"),("ει","ι"),("η","ει"),("ει","η"),("ι","οι"),("οι","ι"),("η","οι"),("οι","η"),
       ("ει","οι"),("οι","ει"),("υ","ι"),("ι","υ"),("υ","η"),("η","υ"),("ε","αι"),("αι","ε")]
ROWS=["ςερτυθιοπ","ασδφγηξκλ","ζχψωβνμ"]
NEAR={}
for r,row in enumerate(ROWS):
    for i,c in enumerate(row):
        n=set(row[max(0,i-1):i+2])
        for o in (r-1,r+1):
            if 0<=o<3: n|=set(ROWS[o][max(0,i-1):i+2])
        NEAR[c]=n-{c}
# feature order: accent, sound-alike, wrong key near, wrong key far, missing, missing-double, extra, extra-double, swap
COST=[2.0,3.5,4.5,6.5,4.5,3.5,4.5,3.5,4.0]
NF=len(COST)
def add(f,k): g=list(f); g[k]+=1; return tuple(g)
Z=(0,)*NF
def case_like(c,ref): return c.upper() if ref.isupper() else c
def step(ids,state):
    h,state=lm.rnn(lm.embed(torch.tensor(ids)[:,None]),state)
    return torch.log_softmax(lm.out(h[:,0]),-1),state
@torch.no_grad()
def beam(left,w,K=64,top_letters=14):
    ids=[1]+V.encode(left)
    h,state=lm.rnn(lm.embed(torch.tensor([ids])),None)
    lp0=torch.log_softmax(lm.out(h[:,-1]),-1)
    n=len(w)
    # hyp: (lm, feats, out, j, edited, pending)
    hyps=[(0.0,Z,"",0,False,"")]; lps=lp0.numpy(); done={}
    for it in range(n+3):
        opts=[]
        for hi,(sc,f,out,j,ed,pend) in enumerate(hyps):
            row=lps[hi]
            def emit(c,f2,j2,ed2,pend2,typed=None):
                for v in variants(c):
                    f3=f2 if typed is None or v==typed else (add(f2,0) if UN.get(v,v)==UN.get(typed,typed) else (add(f2,0) if v in UN else f2))
                    if f3[0]>2 or v not in I: continue
                    s=sc+float(row[I[v]])
                    pri=s-sum(a*b for a,b in zip(COST,f3))
                    opts.append((pri,hi,I[v],s,f3,out+v,j2,ed2,pend2))
            if pend:
                emit(pend[0],f,j,ed,pend[1:]); continue
            bases=[(j,f,ed)]
            if not ed and j<n:
                dbl=(j>0 and w[j]==w[j-1]) or (j+1<n and w[j]==w[j+1])
                bases.append((j+1,add(f,7 if dbl else 6),True))
            for j,f,ed in bases:
                if j==n:
                    key=out; c=sum(a*b for a,b in zip(COST,f))
                    if key not in done or done[key][0]-done[key][2]<sc-c: done[key]=(sc,f,c)
                else:
                    t=w[j]; emit(t,f,j+1,ed,"",typed=t)
                if ed: continue
                best=np.argsort(-row)[:40]
                letters=[V.chars[k] for k in best if V.chars[k].lower() in LET or V.chars[k] in UN][:top_letters]
                for c in letters:
                    b=UN.get(c,c)
                    if j<n and UN.get(w[j],w[j])!=b:
                        kind=2 if b.lower() in NEAR.get(UN.get(w[j],w[j]).lower(),()) else 3
                        emit(b,add(f,kind),j+1,True,"")
                    dbl=(out and UN.get(out[-1],out[-1])==b) or (j<n and UN.get(w[j],w[j])==b)
                    emit(b,add(f,5 if dbl else 4),j,True,"")
                if j+1<n and UN.get(w[j],w[j])!=UN.get(w[j+1],w[j+1]):
                    emit(w[j+1],add(f,8),j+2,True,w[j])
                rest="".join(UN.get(x,x) for x in w[j:]).lower()
                for typed,right in SOUND:
                    if j<n and rest.startswith(typed):
                        r=case_like(right[0],w[j])+right[1:]
                        emit(r[0],add(f,1),j+len(typed),True,r[1:])
        if not opts: break
        opts.sort(key=lambda o:-o[0])
        keep=[]; seen=set()
        for o in opts:
            key=(o[5],o[6],o[7],o[8])
            if key in seen: continue
            seen.add(key); keep.append(o)
            if len(keep)==K: break
        lpt,state=step([o[2] for o in keep],state[:, [o[1] for o in keep]])
        lps=lpt.numpy()
        hyps=[(o[3],o[4],o[5],o[6],o[7],o[8]) for o in keep]
    return done
@torch.no_grad()
def lm_full(left,texts):
    ids=[1]+V.encode(left)
    h,state=lm.rnn(lm.embed(torch.tensor([ids])),None)
    lp0=torch.log_softmax(lm.out(h[0,-1]),-1)
    seqs=[V.encode(t) for t in texts]; m=max(len(s) for s in seqs)
    x=torch.zeros(len(seqs),m,dtype=torch.long)
    for i,s in enumerate(seqs): x[i,:len(s)]=torch.tensor(s)
    h,_=lm.rnn(lm.embed(x[:,:-1]),state.expand(-1,len(seqs),-1).contiguous()) if m>1 else (None,None)
    out=[]
    lp=torch.log_softmax(lm.out(h),-1) if m>1 else None
    for i,s in enumerate(seqs):
        v=float(lp0[s[0]])
        if len(s)>1: v+=float(lp[i,:len(s)-1].gather(-1,x[i,1:len(s),None]).sum())
        out.append(v)
    return out
def split_punct(t):
    a=len(t)-len(t.lstrip(P)); b=len(t.rstrip(P))
    return (t[:a],t[a:b],t[b:]) if b>a else (t,"","")
def cands_for(words,k,keep=24):
    pre,core,post=split_punct(words[k])
    if len(core)<2 or not all(c.lower() in LET or c in UN or c in "ϊϋΐΰ" for c in core): return None
    left=" ".join(words[:k])+(" " if k else "")+pre
    tail=post+("".join(" "+x for x in words[k+1:])); tail=tail[:90] or "\n"
    done=beam(left,core)
    done.setdefault(core,(0.0,Z,0.0))
    top=sorted(done,key=lambda c:-(done[c][0]-done[c][2]))[:keep]
    if core not in top: top[-1]=core
    full=lm_full(left,[c+tail for c in top])
    return {"pre":pre,"core":core,"post":post,"left":left,"tail":tail,
            "c":[(c,full[i],done[c][1],c==core) for i,c in enumerate(top)]}

def fix(words, k, margin=1.0, width=64, letters=14, keep=24):
    """words[k] corrected, using the words before it and after it. Capitalised words inside a sentence (names)
    are left alone; a word changes only when the new one is better by more than `margin`."""
    pre, core, post = split_punct(words[k])
    if len(core) < 2 or not all(c.lower() in LET or c in UN or c in "ϊϋΐΰ" for c in core): return words[k]
    if core[0].isupper() and k > 0: return words[k]
    left = " ".join(words[:k]) + (" " if k else "") + pre
    tail = (post + "".join(" " + w for w in words[k + 1:]))[:90] or "\n"
    done = beam(left, core, K=width, top_letters=letters)
    done.setdefault(core, (0.0, Z, 0.0))
    top = sorted(done, key=lambda c: -(done[c][0] - done[c][2]))[:keep]
    if core not in top: top[-1] = core
    full = lm_full(left, [c + tail for c in top])
    score = {c: full[i] - done[c][2] for i, c in enumerate(top)}
    best = max(score, key=score.get)
    return pre + (best if score[best] - score[core] > margin else core) + post

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("model"); ap.add_argument("--set", default="dev_typo")
    ap.add_argument("--margin", type=float, default=1.0); ap.add_argument("--limit", type=int, default=100)
    a = ap.parse_args()
    use(a.model)
    sets = Path(__file__).resolve().parent.parent / "data" / "sets"
    rows = [json.loads(l) for l in open(sets / f"{a.set}.jsonl", encoding="utf-8")][:a.limit]
    ok_rows = [json.loads(l) for l in open(sets / "dev_spell_ok.jsonl", encoding="utf-8")]
    need = fixed = wrong = 0
    for r in rows:
        t, g = r.get("typed", r["text"]).split(" "), r["text"].split(" ")
        if len(t) != len(g): continue
        for k in range(len(t)):
            if t[k] != g[k]:
                got = fix(t, k, a.margin); need += 1; fixed += got == g[k]; wrong += got != g[k] and got != t[k]
    print(f"{a.set}: fixed {fixed / max(1, need):.1%}, changed into another wrong word {wrong / max(1, need):.1%} of {need}")
    pos = [(r["text"].split(" "), k) for r in ok_rows for k in range(len(r["text"].split(" ")))]
    random.Random(9).shuffle(pos); pos = pos[:a.limit * 2]
    print(f"correct words changed: {sum(fix(w, k, a.margin) != w[k] for w, k in pos) / len(pos):.2%} of {len(pos)}")

if __name__ == "__main__":
    torch.set_grad_enabled(False)
    main()
