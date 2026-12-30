import datetime as dt
import json, os, pathlib, re, sqlite3, subprocess, sys, time, uuid
from contextlib import closing

P = pathlib.Path
base = P(__file__).resolve().parent
home = P(os.environ.get('CODEX_HOME') or P.home()/'.codex')
state = base/'watch.json'
# Written only in the private installation directory by setup.ps1.
cli_file = base/'codex.path'
cli = P(cli_file.read_text('utf-8-sig').strip()) if cli_file.is_file() else None
prompt = ('上一次任务因额度耗尽而中断，现在请继续原任务。先核对已有进度、文件和正在运行的进程，'
          '避免重复执行已完成的操作。遵守原有范围和权限，如需用户确认、缺少必要工具或任务已完成，请停止并说明。')

def ready(cwd):
    return bool(cli and cli.is_absolute() and cli.is_file() and P(cwd).is_dir())

def read():
    return json.loads(state.read_text('utf8')) if state.exists() else {}

def save(data):
    tmp = state.with_suffix('.tmp')
    tmp.write_text(json.dumps(data, ensure_ascii=False), 'utf8')
    os.replace(tmp,state)

def lookup(key, byname=False):
    db = max(home.glob('state_[0-9]*.sqlite'),key=lambda p:int(p.stem.split('_')[1]))
    with closing(sqlite3.connect(db.as_uri()+'?mode=ro',uri=True,timeout=2)) as sql:
        col = "coalesce(nullif(name,''),title)" if byname else "id"
        rows = sql.execute('select id,rollout_path,cwd,source,creator_account_id,sandbox_policy from threads where archived=0 and '+col+'=? limit 2',(key,)).fetchall()
    if len(rows)!=1:
        raise ValueError('标题重复，请重命名后按 F8' if rows else '未匹配到本地对话，请等标题稳定后重试')
    tid,path,cwd,source,account,sandbox=rows[0]
    if source not in ('vscode','cli','appServer') or not P(path).resolve().is_relative_to((home/'sessions').resolve()) or not path.endswith(tid+'.jsonl') or str(uuid.UUID(tid))!=tid:
        raise ValueError('仅支持本机 Codex 主对话')
    profile=json.loads(sandbox)
    mode=profile.get('type')
    if mode=='managed' and not any(x.get('access')=='write' and x['path'].get('type')=='path' and P(cwd).is_relative_to(P(x['path']['path'])) for x in profile.get('file_system',{}).get('entries',[])):
        mode='read-only'
    return tid,P(path),cwd,account,mode

def reset_time(msg,stamp,limits):
    then=dt.datetime.fromisoformat(stamp).astimezone().replace(tzinfo=None)
    m=re.search(r'try again at\s+(?:(\w+)\s+(\d+)(?:st|nd|rd|th)?,?\s+(\d{4})\s+)?(\d+):(\d+)\s*(AM|PM)',msg,re.I)
    if m:
        mon,day,year,h,minute,ap=m.groups()
        value=then.replace(hour=int(h)%12+12*(ap.upper()=='PM'),minute=int(minute),second=0,microsecond=0)
        if mon:
            month='jan feb mar apr may jun jul aug sep oct nov dec'.split().index(mon[:3].lower())+1
            value=value.replace(year=int(year),month=month,day=int(day))
        elif value<then.replace(second=0,microsecond=0):
            value+=dt.timedelta(days=1)
        return value.timestamp()+120
    times=[x['resets_at'] for x in limits if x and x.get('used_percent',0)>=99 and x.get('resets_at',0)>then.timestamp()]
    return max(times)+120 if times else None

def last(path):
    # Read backwards. Only terminal events from the latest turn can authorize a retry.
    with path.open('rb') as f:
        pos=f.seek(0,2)
        rest=b''
        end=None
        while pos:
            n=min(262144,pos)
            pos-=n
            f.seek(pos)
            lines=(f.read(n)+rest).split(b'\n')
            rest=lines.pop(0) if pos else b''
            for line in reversed(lines):
                if not line: continue
                if b'"type":"event_msg"' not in line[:120]: continue
                e=json.loads(line)
                a=e['payload']
                k=a['type']
                if end:
                    if k=='token_count' and (r:=a.get('rate_limits')) and r.get('limit_id')=='codex':
                        return (*end[:2],reset_time('',end[2],[r.get('primary'),r.get('secondary')]))
                    if k=='task_started': return (*end[:2],None)
                    continue
                turn=a.get('turn_id')
                if k=='task_started': return turn,'running',None
                if k in ('turn_aborted','task_complete','error'):
                    err=a.get('error') or (a if k=='error' else {})
                    if isinstance(err,dict) and err.get('codex_error_info')=='usage_limit_exceeded':
                        due=reset_time(err.get('message',''),e['timestamp'],[])
                        if due: return turn,'limit',due
                        end=(turn,'limit',e['timestamp'])
                    elif k!='error': return turn,'done',None
        if end: return (*end[:2],None)
    return None,'unknown',None

def show(ts):
    return time.strftime('%m月%d日 %H:%M',time.localtime(ts))

def toggle(title,inspect=False):
    tid,path,cwd,account,policy=lookup(title,True)
    data=read()
    if inspect:
        turn,status,due=last(path)
        job=data.get(tid)
        if job and job.get('launched'): return '已启动 CLI，等待确认'
        if job and job['turn']==turn and time.time()<job['until']:
            if status=='running': return '已开启 · 正在监控本轮任务。F8 可取消'
            if status=='limit' and due: return '已开启 · 预计 '+show(max(time.time(),due))+' 续跑'
        if status in ('running','limit'): return '未开启 · 按 F8 可开启本轮自动续跑'
        return '未开启 · 请先发送任务，执行中再按 F8'
    if tid in data:
        if data[tid].get('launched'): return 'CLI 已启动，等待确认。不会重复启动'
        del data[tid]
        save(data)
        return '已取消等待。不会中止已经启动的任务'
    turn,status,due=last(path)
    if not turn or status not in ('running','limit'):
        return '未开启。仅支持执行中或刚因额度暂停的任务'
    if not ready(cwd): return '未开启。CLI 或原目录不存在'
    if status=='limit' and due is None: return '未开启。无法确定重置时间'
    data[tid]=dict(turn=turn,account=account,cwd=cwd,policy=policy,until=time.time()+10*86400,due=due)
    save(data)
    return ('已开启，预计 '+show(max(time.time(),due))+' 续跑' if due else '已开启，若本轮额度耗尽将自动续跑')+'。再次点击取消'

def panel(title):
    data=read()
    tid=None
    if data and title:
        try: tid=lookup(title,True)[0]
        except ValueError: pass
    job=data.pop(tid,None)
    mode='off' if not job else 'start' if job.get('launched') else 'wait' if job['due'] else 'armed'
    other=min((j['due'] for j in data.values() if j.get('due') and not j.get('launched')),default=0)
    return '|'.join(map(str,[mode,int((job or {}).get('due') or 0),len(data),int(other)]))

def launch(tid,cwd,policy):
    # Never use --last or bypass approval. Preserve read-only for restrictive profiles.
    mode='workspace-write' if policy in ('workspace-write','managed','danger-full-access') else 'read-only'
    args=[str(cli),'exec','-s',mode,'resume','--skip-git-repo-check',tid,prompt]
    subprocess.Popen(args,cwd=cwd,stdin=subprocess.DEVNULL,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL,creationflags=subprocess.CREATE_NO_WINDOW)

def check():
    data=read()
    out=[]
    for tid,job in list(data.items()):
        note=''
        try:
            if time.time()>job['until']: raise ValueError('已超过十天，已取消')
            _,path,cwd,account,policy=lookup(tid)
            if (account,cwd,policy)!=(job['account'],job['cwd'],job['policy']): raise ValueError('会话设置已变更，已取消')
            turn,status,due=last(path)
            if job.get('launched'):
                if turn!=job['turn'] and turn:
                    note='仍受额度限制，请检查对话' if status=='limit' else '原会话已有新一轮，自动等待已结束'
                elif time.time()-job['launched']<120: continue
                else: note='未检测到新一轮，请检查 CLI 登录或会话占用'
            elif turn!=job['turn'] or status!='limit' and status!='running':
                note='原轮次已结束或切换，已解除等待'
            elif status=='running': continue
            elif not due: note='无法确定重置时间，已停止'
            elif time.time()<due:
                if job['due']!=due:
                    job['due']=due
                    save(data)
                    out.append('额度暂停，预计 '+show(due)+' 续跑')
                continue
            else:
                if not ready(cwd): raise ValueError('CLI 或目录不存在，已停止')
                if last(path)!=(turn,status,due): continue
                # Consume before dispatch, including across restarts.
                del data[tid]
                save(data)
                try:
                    launch(tid,cwd,policy)
                    note='已启动 CLI，正在检查续跑结果'
                    data[tid]=dict(job,launched=time.time())
                    save(data)
                except OSError: note='CLI 启动失败，请检查原对话'
                out.append(note)
                continue
        except ValueError as ex:
            if isinstance(ex,json.JSONDecodeError): continue
            note=str(ex)
        except (OSError,sqlite3.Error): continue
        del data[tid]
        save(data)
        out.append(note)
    return '；'.join(out)

if __name__=='__main__':
    sys.stdout.reconfigure(encoding='utf8')
    try:
        cmd=sys.argv[1]
        if cmd=='panel': print(panel(sys.stdin.buffer.read().decode('utf-8-sig')))
        elif cmd=='check': print(check())
        elif cmd in ('toggle','inspect'): print(toggle(sys.stdin.buffer.read().decode('utf-8-sig'),inspect=cmd=='inspect'))
        elif cmd=='clear': save({});print('已取消全部等待，不影响已启动的任务')
        elif cmd=='status': print('等待中 '+str(len(read()))+' 个会话')
    except Exception as ex:
        print(str(ex) if type(ex)==ValueError else '检查失败 '+type(ex).__name__)
