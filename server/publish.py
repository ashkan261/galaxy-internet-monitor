#!/usr/bin/env python3
"""Publish a verified release via existing SSH access (no stored credentials)."""
import argparse, hashlib, json, pathlib, re, subprocess, tempfile
p=argparse.ArgumentParser()
p.add_argument('archive',type=pathlib.Path)
p.add_argument('version')
p.add_argument('--host',required=True,help='SSH account, e.g. deploy@example.com')
p.add_argument('--directory',required=True,help='Absolute document root directory of /galaxy-internet-monitor/update')
p.add_argument('--notes',default='')
p.add_argument('--dry-run',action='store_true')
a=p.parse_args()
if not re.fullmatch(r'\d+\.\d+\.\d+(?:\.\d+)?',a.version):p.error('invalid version')
if not re.fullmatch(r'[A-Za-z0-9._@-]+',a.host) or a.host.startswith('-'):p.error('invalid SSH host')
if not re.fullmatch(r'/[A-Za-z0-9/_.-]+',a.directory) or '..' in a.directory.split('/'):p.error('invalid directory')
if not a.archive.is_file() or a.archive.suffix.lower()!='.zip':p.error('release ZIP not found')
release='Galaxy-Internet-Monitor-'+a.version+'.zip'
url='https://projects.mahinfallah.com/galaxy-internet-monitor/update/'+release
digest=hashlib.sha256(a.archive.read_bytes()).hexdigest()
manifest={'version':a.version,'url':url,'sha256':digest,'notes':a.notes}
print(json.dumps(manifest,indent=2))
if a.dry_run:raise SystemExit(0)
with tempfile.TemporaryDirectory() as tmp:
    m=pathlib.Path(tmp)/'manifest.json'
    m.write_text(json.dumps(manifest,indent=2),encoding='utf-8')
    base=a.directory.rstrip('/')
    subprocess.run(['ssh',a.host,'mkdir','-p',base],check=True)
    subprocess.run(['scp',str(a.archive),a.host+':'+base+'/'+release+'.part'],check=True)
    subprocess.run(['ssh',a.host,'mv',base+'/'+release+'.part',base+'/'+release],check=True)
    subprocess.run(['scp',str(m),a.host+':'+base+'/manifest.json.part'],check=True)
    subprocess.run(['ssh',a.host,'mv',base+'/manifest.json.part',base+'/manifest.json'],check=True)
print('Published release archive, then manifest.')
