// mock Rahkaran, made-up people. MODE: iframe | direct | broken
const http=require('http'),fs=require('fs'),MODE=process.argv[2],PORT=+process.argv[3];
const db=[["علی نمونه","0012345679","101","1402/10/01","1402/12/29"],["علی نمونه","0012345679","88","1402/07/01","1402/09/30"],["مریم آزمایشی","0499370899","102","1402/11/05","1402/12/29"],
["رضا فرضی","1122334451","103","1402/10/01","1402/12/29"],["رضا فرضی","1122334451","104","1402/10/01","1402/12/29"],["سارا الگو","2233445562","105","1402/10/01","1402/12/29"]].map((r,i)=>({i,r,att:[]}));
for(let k=0;k<20;k++)db.push({i:db.length,r:["دیگر "+k,"99"+k,"9"+k,"1402/10/01","1402/12/29"],att:[]});
const fa=s=>s.replace(/\d/g,d=>'۰۱۲۳۴۵۶۷۸۹'[d]);const L='lstEntities_Grid_MasterTableView',H='<!doctype html><meta charset=utf8><body dir=rtl style="margin:0">';
const shell=H+`<div class="tabs-strip"><div class="tabs"><div class="current ready"><img src="/x/Staff_EmployeeStatuteList.svg" width=9><span>فهرست</span><a>x</a></div></div></div><div class="pages"><div class="current"><iframe src="/List.aspx" style="width:100%;height:600px;border:7px solid"></iframe></div></div>
<style>.tabs>div{display:inline-block;padding:8px}.pages>div:not(.current){display:none}</style><script>
const T=document.querySelector('.tabs'),P=document.querySelector('.pages');function sel(i){[...T.children].forEach((t,k)=>t.classList.toggle('current',k==i));[...P.children].forEach((t,k)=>t.classList.toggle('current',k==i))}
T.onclick=e=>{const d=e.target.closest('.tabs>div'),i=[...T.children].indexOf(d);if(e.target.tagName=='A'){d.remove();P.children[i].remove();sel(0)}else sel(i)};
function openOrder(i){T.insertAdjacentHTML('beforeend','<div><img src="Icons/Form.gif"><span>حکم</span><a>x</a></div>');P.insertAdjacentHTML('beforeend','<div><iframe style="width:100%;height:600px;border:7px solid" src="/HCM/Staff/EmployeeStatutePages/Edit.aspx?i='+i+'"></iframe></div>');sel(T.children.length-1)}</script>`;
const list=H+`<div id=o></div><script>
let v='',busy=false;window.Sys={WebForms:{PageRequestManager:{getInstance:()=>({get_isInAsyncPostBack:()=>busy})}}};
const cols=['_x','SgTextBox_FullName','SgTextBox_EmployeeCode','SgTextBox_Number','SgDatePicker_ApplyDate','SgDatePicker_ExpiryDate'];
const DB=${JSON.stringify(db.map(d=>[d.i,...d.r.map((x,k)=>k?fa(x):x)]))};const n=s=>s.replace(/[۰-۹]/g,c=>'۰۱۲۳۴۵۶۷۸۹'.indexOf(c));
function draw(){o.innerHTML='<table><tr class=rgFilterRow>'+cols.map((c,i)=>'<td>'+(i?'<input size=10 id="${L}_ctl02_ctl03_'+c+'">':'')).join('')+'</table><div style="height:300px;overflow:auto"><table id="${L}" style="user-select:none">'+DB.filter(r=>n(r[2]).includes(v)).map(r=>'<tr class=rgRow data-i='+r[0]+'>'+r.map(c=>'<td style="padding:9px">'+c).join('')).join('')+'</table></div>';
const c=document.querySelector('[id$=EmployeeCode]');c.value=v;c.onkeydown=e=>{if(e.key=='Enter'){v=c.value;busy=true;setTimeout(()=>{busy=false;draw()},700)}};document.getElementById('${L}').ondblclick=e=>parent.openOrder(e.target.closest('tr').dataset.i)}draw()</script>`;
const A='ext4_grdAttachments',C=A+'_ClientTemplates',icon=(n,f)=>`<li style="display:inline-block"><a class=rtbWrap href="#" onclick="${f};return false"><img class=rtbIcon src="../Icons/${n}.gif" alt="${n}"></a></li>`;
const edit=d=>H+`<div id=usrTop_tlbMain>${icon('Save','bad()')}${icon('Reload','location.reload()')}</div><div id=usrTop_tbsExtensions><a class=rtsLink href="#" onclick="tab(0)"><span class=rtsTxt>اطلاعات اصلی</span></a> <a href="#" onclick="tab(1)"><span class=rtsTxt>یادداشت</span></a></div>
<div id=m><input id=fvEmployeeStatute_txtNationalID value="${fa(d.r[1])}"><input id=fvEmployeeStatute_txtNumber value="${fa(d.r[2])}"><input id=fvEmployeeStatute_dtApplyDate_MaskedTextBox value="${fa(d.r[3])}"><input id=fvEmployeeStatute_dtExpiryDate_MaskedTextBox value="${fa(d.r[4])}" disabled></div>
<div id=nt style="display:none;padding-top:900px"><div id=${A}_tlbCommand>${icon('Add','add()')}${icon('Remove','bad()')}${icon('Save','save()')}</div>
<div id=${C} style="display:none"><div id=e0><input id=${C}_txtTitle></div><div id=e1><div id=${C}_fuAttachment_fileName></div><a href="javascript:$find('${C}_fuAttachment').showUploadDialog();">فایل</a></div></div>
<div id=${A}_radGrid><table id=${A}_radGrid_ctl00 border=1></table></div></div><script>
let att=${JSON.stringify(d.att)},nw=null,file=null;const $=i=>document.getElementById(i);
function bad(){fetch('/bad')}
function tab(i){m.style.display=i?'none':'';if(i)setTimeout(()=>{nt.style.display='';setTimeout(draw,2200)},500);else nt.style.display='none'}
function draw(){$('${A}_radGrid_ctl00').innerHTML=att.map(a=>'<tr class=rgRow><td class=rowInd>.<td>'+a+'<td>f<td><td>').join('')}
function add(){$('${A}_radGrid_ctl00').insertAdjacentHTML('beforeend','<tr class=rgRow id=nw><td class=rowInd><input id=__sgGridFocusCatcherInput_head size=1><td width=200>&nbsp;<td width=200>&nbsp;<td><td>');
const r=$('nw');const E0=e0,E1=e1;r.cells[1].onclick=()=>{if(r.cells[1].contains(E0))return;r.cells[1].textContent='';r.cells[1].append(E0)};r.cells[2].onclick=()=>{if(!r.cells[2].contains(E1)){r.cells[2].textContent='';r.cells[2].append(E1);const t=$('${C}_txtTitle').value;$('${C}').append(E0);r.cells[1].textContent=t;window.title_=t}}}
function done(n){$('${C}_fuAttachment_fileName').textContent=n;file=n;document.querySelector('.dlg')?.remove()}
window.$find=()=>({showUploadDialog(){${MODE=='direct'?`const i=document.createElement('input');i.type='file';i.onchange=()=>up(i.files[0]);i.click()`:MODE=='broken'?'':`document.body.insertAdjacentHTML('beforeend','<div class=dlg style="position:fixed;top:40px;left:40px;background:#fff;border:1px solid"><iframe src="/up"></iframe></div>')`}}});
async function up(f){const b=await f.arrayBuffer();setTimeout(()=>done(f.name+':'+b.byteLength),600)}
async function save(){await fetch('/save?i=${d.i}&t='+encodeURIComponent(window.title_+'')+'&f='+encodeURIComponent(file))}</script>`;
const upl=H+`<input type=file id=f><br><input type=submit value="تأیید" onclick="f.files[0]&&parent.up(f.files[0])">`;
http.createServer((q,s)=>{const u=new URL(q.url,'http://x');s.setHeader('content-type','text/html; charset=utf-8');
if(u.pathname=='/Shell.aspx')return s.end(shell);if(u.pathname=='/List.aspx')return s.end(list);if(u.pathname.endsWith('/Edit.aspx'))return setTimeout(()=>s.end(edit(db[+u.searchParams.get('i')])),400);
if(u.pathname=='/up')return s.end(upl);if(u.pathname=='/bad'){console.log('BAD CLICK');return s.end()}
if(u.pathname=='/save'){const p=u.searchParams;db[+p.get('i')].att.push(p.get('t'));console.log('SAVED',db[+p.get('i')].r[2],p.get('t'),p.get('f'));return s.end()}s.statusCode=404;s.end()}).listen(PORT);
