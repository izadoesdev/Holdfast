"""Farm only. LanSockets --invite drives this simulator through stdin/stdout.
The simulation build of InviteGateway accepts only IPv4 loopback.
"""
import socket,threading,struct,ipaddress,time
from http.server import HTTPServer,BaseHTTPRequestHandler
loop='127.0.0.1'
service="urn:schemas-upnp-org:service:WANIPConnection:2"
class Router(BaseHTTPRequestHandler):
 def log_message(self,*a):pass
 def give(self,msg,status=200):
  b=msg.encode()
  self.send_response(status);self.send_header("Content-Length",str(len(b)));self.end_headers();self.wfile.write(b)
 def do_GET(self):
  path='http://192.0.2.1/control' if case=='redirect' else '/control'
  self.give(f'<root xmlns="urn:schemas-upnp-org:device-1-0"><device><serviceList><service><serviceType>{service}</serviceType><controlURL>{path}</controlURL></service></serviceList></device></root>')
 def do_POST(self):
  req=self.rfile.read(int(self.headers['Content-Length']))
  op=self.headers['SOAPAction'].strip('"').split('#')[-1]
  value=''
  if op=='GetExternalIPAddress':value=f'<NewExternalIPAddress>{address}</NewExternalIPAddress>'
  if op=='AddPortMapping':
   assert b'<NewLeaseDuration>120</NewLeaseDuration>' in req
   events.append('add')
   if case=='igdLost' or case=='igdRenew' and len(events)==2:self.close_connection=True;return
  if op=='DeletePortMapping':
   events.append('del')
   if case=='igdDelete' and events.count('del')==1:self.close_connection=True;return
  if op=='GetSpecificPortMappingEntry':
   if not events and case not in ('occupied','sameClient'):
    code=501 if case=='lookupFailed' else 714
    self.give(f'<s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/"><s:Body><s:Fault><detail><UPnPError xmlns="urn:schemas-upnp-org:control-1-0"><errorCode>{code}</errorCode></UPnPError></detail></s:Fault></s:Body></s:Envelope>',500)
    # HTTP/1.0 serves one request. Keep the socket open briefly after the
    # lookup so a pooled Add would land on the connection being closed.
    if case=='igdLost':time.sleep(.05)
    return
   client='127.0.0.2' if case=='occupied' else loop
   value=f'<NewPortMappingDescription>{"router rule" if case=="igdRenamed" else "Holdfast"}</NewPortMappingDescription><NewLeaseDuration>{0 if case=="permanent" else lifetime}</NewLeaseDuration><NewInternalClient>{client}</NewInternalClient><NewInternalPort>49360</NewInternalPort>'
  self.give(f'<s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/"><s:Body><u:{op}Response xmlns:u="{service}">{value}</u:{op}Response></s:Body></s:Envelope>')
http=HTTPServer((loop,0),Router)
def serve(s):
 global address
 while True:
  data,addr=s.recvfrom(4096);reply=b'bad'
  if data.startswith(b'M-SEARCH'):
   reply=f"HTTP/1.1 200 OK\r\nLOCATION: http://127.0.0.1:{http.server_port}/igd\r\n\r\n".encode()
  if case.startswith('pcp') and data[0]==2:
   if data[1]==0:
    assert len(data)==24
    s.sendto(bytes([2,128])+bytes(22),addr)
    continue
   assert data[36]==6 and data[40:42]==struct.pack('!H',49360)
   if case=='pcpRestore':assert data[42:44]==struct.pack('!H',53219)
   reply=bytearray(data);reply[1]=129
   if case=='pcpnonce' and data[7]:reply[24]^=1
   if case=='pcpRefuse':
    reply[3]=2;events.append('refused');s.sendto(reply,addr);continue
   events.append('add' if data[7] else 'del')
   if data[7] and (case=='pcpLost' or case=='pcpRenew' and len(events)==2):continue
   if case=='pcpDelete' and not data[7] and events.count('del')==1:continue
   reply[4:8]=struct.pack('!I',lifetime if data[7] else 0)
   if case=='pcpMoved' and len(events)>1:address='93.184.216.35'
   reply[42:44]=struct.pack('!H',53220 if case=='pcpMoved' and len(events)>1 else 53219)
   reply[44:60]=ipaddress.ip_address('::ffff:'+address).packed
  if (case.startswith('pmp') or case=='pcpRefuse') and data[0]==0:
   if data[1]==0:reply=b'\0\x80'+bytes(6)+socket.inet_aton(address)
   else:
    assert data[1]==2
    events.append('add' if data[11] else 'del')
    if data[11] and (case=='pmpLost' or case=='pmpRenew' and len(events)==2):continue
    if case=='pmpDelete' and not data[11] and events.count('del')==1:continue
    reply=b'\0\x82'+bytes(6)+data[4:6]+(data[4:6] if case=='pmpWin' else struct.pack('!H',53219))+struct.pack('!I',lifetime if data[11] else 0)
  s.sendto(reply,addr)
for port in (1900,5351):
 s=socket.socket(socket.AF_INET,socket.SOCK_DGRAM);s.bind((loop,port));threading.Thread(target=serve,args=(s,),daemon=True).start()
threading.Thread(target=http.serve_forever,daemon=True).start()
for case in ('pmpWin','pmpPage','pcp','pmp','igd','pcpnonce','pcpLost','pmpLost','igdLost','pcpRenew','pmpRenew','igdRenew','pcpDelete','pmpDelete','igdDelete','pcpRefuse','pcpLong','pcpRestore','pcpMoved','igdRenamed','permanent','occupied','sameClient','lookupFailed','pcpYear','redirect','cgn'):
 events=[];address='100.64.1.3' if case=='cgn' else '93.184.216.34'
 lifetime=31536000 if case=="pcpYear" else 5 if case.endswith('Renew') else 3600 if case in ('pcpLong','pcpMoved') else 2
 print(case,flush=True)
 if input()!='done':raise RuntimeError(case)
 expected=['add','add','del']
 if case in ('permanent','pcpnonce','pcpLost','pmpLost','igdLost'):expected=['add','del']
 if case in ('occupied','sameClient','lookupFailed'):expected=[]
 if case=='pcpYear':expected=['add','del']
 if case.endswith('Renew'):expected=['add','add','add','del']
 if case in ('redirect','cgn'):expected=[]
 if case.endswith('Delete'):expected.append('del')
 if case=='pcpRefuse':expected.insert(0,'refused')
 if case in ('pcpLong','pmpPage','pmpWin'):expected=['add','del']
 if events!=expected:raise RuntimeError((case,events))
