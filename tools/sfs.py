import sys, re
def parse(path):
    lines = open(path, encoding='utf-8-sig').read().split('\n')
    root = {'name':'ROOT','vals':[],'kids':[]}
    stack=[root]; pending=None
    for raw in lines:
        s=raw.strip()
        if not s or s.startswith('//'): continue
        if s=='{':
            n={'name':pending,'vals':[],'kids':[]}; stack[-1]['kids'].append(n); stack.append(n); pending=None
        elif s=='}':
            stack.pop()
        elif '=' in s:
            k,v=s.split('=',1); stack[-1]['vals'].append((k.strip(),v.strip()))
        else:
            pending=s
    return root
def get(n,k,d=None):
    for a,b in n['vals']:
        if a==k: return b
    return d
if __name__=='__main__':
    r=parse(sys.argv[1]); g=r['kids'][0]
    print('GAME vals:',[(k,v) for k,v in g['vals'] if k in('Mode','Title','scene','Status')])
    for k in g['kids']:
        sz=len(str(k))
        print(k['name'], get(k,'name',''), 'kids=',len(k['kids']), 'size~',sz)
