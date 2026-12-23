'use strict';
// One manually placed responsive ad per full page load. Do not repeat requests on
// searches, sorts, detail dialogs or hash routing. Google CMP controls consent.
(() => {
  const CLIENT='ca-pub-6220135529861385';
  const HOST='keiya810creator-whikura.github.io';
  const SLOT={desktop:'3191517260',mobile:'6383134302'};
  let started=false;
  function start(){
    if(started || location.protocol!=='https:' || location.hostname!==HOST ||
       !/^\/MixMaster\/wiki\/(?:index\.html)?$/.test(location.pathname))return;
    started=true;
    const desktop=window.matchMedia('(min-width: 781px)').matches;
    const host=document.getElementById(desktop?'ad-sidebar':'ad-bottom');
    if(!host)return;
    const ad=document.createElement('ins');
    ad.className='adsbygoogle';
    ad.style.display='block';
    ad.setAttribute('data-ad-client',CLIENT);
    ad.setAttribute('data-ad-slot',desktop?SLOT.desktop:SLOT.mobile);
    ad.setAttribute('data-ad-format','auto');
    ad.setAttribute('data-full-width-responsive','true');
    const label=document.createElement('div');
    label.className='wiki-ad-label';
    label.textContent='広告';
    const script=document.createElement('script');
    script.async=true;
    script.crossOrigin='anonymous';
    script.src='https://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js?client='+CLIENT;
    script.addEventListener('load',()=>{
      host.append(label,ad);
      host.hidden=false;
      document.documentElement.classList.add(desktop?'wiki-ad-desktop':'wiki-ad-mobile');
      // The slot is visible and measurable before calling the official queue.
      const observer=new MutationObserver(()=>{
        if(ad.getAttribute('data-ad-status')==='unfilled'){
          host.hidden=true;
          document.documentElement.classList.remove('wiki-ad-desktop','wiki-ad-mobile');
          observer.disconnect();
        }
      });
      observer.observe(ad,{attributes:true,attributeFilter:['data-ad-status']});
      try{(window.adsbygoogle=window.adsbygoogle||[]).push({});}
      catch(error){host.hidden=true;document.documentElement.classList.remove('wiki-ad-desktop','wiki-ad-mobile');observer.disconnect();}
    },{once:true});
    // With blockers, the original layout remains unchanged.
    document.head.append(script);
  }
  window.addEventListener('mixwiki:ready',start,{once:true});
})();
