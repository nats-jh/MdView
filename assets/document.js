(function(){
 'use strict';
 var host=window.mdviewNative===true, lastQuery='';
 function text(el){return typeof el.textContent==='string'?el.textContent:el.innerText;}
 function copy(button){
  var value=text(button.parentNode.getElementsByTagName('code')[0]);
  function done(ok){button.innerText=ok?'복사됨':'복사 실패';setTimeout(function(){button.innerText='복사';},1500);}
  if(host){try{done(window.external.Copy(value));}catch(e){done(false);}return;}
  function fallback(){var area=document.createElement('textarea');area.value=value;area.setAttribute('readonly','');area.style.position='fixed';area.style.left='-9999px';document.body.appendChild(area);area.select();var ok=false;try{ok=document.execCommand('copy');}catch(e){}document.body.removeChild(area);done(ok);}
  if(navigator.clipboard&&window.isSecureContext){navigator.clipboard.writeText(value).then(function(){done(true);},fallback);}else{fallback();}
 }
 var buttons=document.querySelectorAll('.copy');for(var i=0;i<buttons.length;i++){buttons[i].onclick=function(){copy(this);};}
 window.setView=function(dark,zoom,x,y){document.body.className=dark?'dark':'';document.body.style.fontSize=(16*zoom/100)+'px';var b=document.getElementById('theme-toggle');if(b)b.innerText=dark?'밝은 화면':'어두운 화면';window.scrollTo(x||0,y||0);};
 window.toggleTheme=function(){var zoom=parseFloat(document.body.style.fontSize||'16')*100/16;window.setView(document.body.className!=='dark',zoom,window.pageXOffset,window.pageYOffset);};
 window.getScroll=function(){return (window.pageXOffset||document.documentElement.scrollLeft||0)+','+(window.pageYOffset||document.documentElement.scrollTop||0);};
 window.getSelectionText=function(){if(document.selection)return document.selection.createRange().text||'';return window.getSelection?String(window.getSelection()):'';};
 window.findText=function(query){
  if(!query)return false;
  if(document.body.createTextRange){var range=document.body.createTextRange();if(query===lastQuery&&document.selection&&document.selection.type==='Text'){try{range.setEndPoint('StartToEnd',document.selection.createRange());}catch(e){}}var found=range.findText(query);if(!found){range=document.body.createTextRange();found=range.findText(query);}if(found){range.select();range.scrollIntoView();}lastQuery=query;return found;}
  return window.find?window.find(query,false,false,true):false;
 };
 if(host){window.onerror=function(message,source,line){try{window.external.ReportError(String(message),line||0);}catch(err){}return true;};
 document.onclick=function(e){e=e||window.event;var a=e.target||e.srcElement;while(a&&a.tagName!=='A')a=a.parentNode;if(a){var href=a.getAttribute('href');if(href&&href.charAt(0)!=='#'){if(e.preventDefault)e.preventDefault();e.returnValue=false;try{window.external.OpenLink(href);}catch(err){}return false;}}};
 document.oncontextmenu=function(e){e=e||window.event;if(e.preventDefault)e.preventDefault();e.returnValue=false;window.external.OpenContextMenu(window.getSelectionText(),e.screenX||0,e.screenY||0);return false;};
 document.onkeydown=function(e){e=e||window.event;var k=e.keyCode,action='';
  if(e.ctrlKey&&!e.altKey&&!e.shiftKey&&(k===67||k===45||k===65)){if(e.preventDefault)e.preventDefault();e.returnValue=false;if(k===65)document.execCommand('SelectAll',false,null);else{var selected=window.getSelectionText();if(selected)window.external.Copy(selected);}return false;}
  if(k===116)action='reload';else if(e.ctrlKey){if(k===70)action='find';if(k===79)action='open';if(k===9)action=e.shiftKey?'tabPrevious':'tabNext';if(k===33)action='tabPrevious';if(k===34)action='tabNext';if(k===87||k===115)action='tabClose';if(k===187||k===107)action='zoomIn';if(k===189||k===109)action='zoomOut';if(k===48||k===96)action='zoomReset';}if(action){try{window.external.Shortcut(action);}catch(err){}if(e.preventDefault)e.preventDefault();e.returnValue=false;return false;}};
 document.onmousewheel=function(e){e=e||window.event;if(e.ctrlKey){try{window.external.Shortcut(e.wheelDelta>0?'zoomIn':'zoomOut');}catch(err){}e.returnValue=false;return false;}};}
})();
