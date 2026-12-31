(function readShelf(job){
    "use strict";
    const url = new URL(location.href);
    const at = job.offset;
    const tier = job.deals ? 'tierDiscouted' : 'tierFree';
    const official = u => u.origin==='https://store.epicgames.com' && !u.username && !u.password;
    const product = /^\/(?:[a-z]{2}(?:-[a-z]{2})?\/)?p\/([a-z0-9][a-z0-9_-]{0,149})\/?$/i;
    function pageOffset(u) {
        const p=u.searchParams;
        if(!official(u) || !/^\/(?:[a-z]{2}(?:-[a-z]{2})?\/)?browse\/?$/i.test(u.pathname) ||
            ['priceTier','category','start','count','sortBy','sortDir'].some(k=>p.getAll(k).length>1) ||
            p.get('priceTier')!==tier || p.get('category')!=='Game' ||
            (job.deals && (p.get('sortBy')!=='currentPrice' || p.get('sortDir')!=='ASC')) ||
            (p.has('count') && p.get('count')!=='40'))return -1;
        const raw=p.get('start')??'0';
        return /^\d+$/.test(raw) && Number.isSafeInteger(Number(raw)) && Number(raw)%40===0 ? Number(raw) : -1;
    }
    if(!Number.isSafeInteger(at) || at<0 || pageOffset(url)!==at)return null;
    const str = s => (s || '').replace(/\s+/g,' ').trim();
    const read = el => str(el && (el.innerText || el.textContent));
    const visible = el=>el && el.getClientRects().length>0 &&
        (!el.checkVisibility || el.checkVisibility({opacityProperty:true,visibilityProperty:true}));
    // A full-card link can be an opacity:0 overlay. Accept it only inside a
    // visible, single-product card whose visible title corroborates the link.
    const overlay = (a,box) => {
        if(box===a || !visible(box) || a.closest('[aria-hidden="true"],[hidden],[inert]'))return false;
        const style=getComputedStyle(a);
        if(style.display==='none' || style.visibility!=='visible' || style.pointerEvents==='none')return false;
        if(!a.getClientRects().length && style.display!=='contents')return false;
        const name=str(a.getAttribute('aria-label') || a.getAttribute('title') || read(a.querySelector('h2,h3,[role="heading"]')) || read(a));
        return name.length>0 && name.length<=210 && Array.from(box.querySelectorAll('span,div,p,h2,h3,[role="heading"]'))
            .some(e=>visible(e) && !e.closest('[aria-hidden="true"]') && read(e)===name);
    };
    const root = document.querySelector('main') || document.querySelector('[id="main-focus"]') || document;
    const links=Array.from(root.querySelectorAll('a[href]'));
    const entries=new Map();
    let hasNext=false, pages=false, normalPrice=false, found=0;
    for(const a of links){
        let u;
        try { u = new URL(a.getAttribute('href'),location.href); } catch {continue;}
        if(!official(u))continue;
        if(/\/browse\/?$/i.test(u.pathname) && u.searchParams.has('start')){
            if(!visible(a))continue;
            const offset=pageOffset(u);
            if(offset>=0){
                pages=true;
                if(offset===at+40)hasNext=true;
            }
            continue;
        }
        const path=u.pathname.match(product);
        if(!path)continue;
        const slug=path[1].toLowerCase();
        if(entries.has(slug))continue;
        let box = a.closest('li') || a.closest('article') || a.closest('[data-testid="offer-card"]') || a;
        // Image and title commonly link to the same game. Never use a shared
        // container's price if it also links to an unrelated product.
        if(!visible(box) || (!visible(a) && !overlay(a,box)) || Array.from(box.querySelectorAll('a[href*="/p/"]')).some(other=>{
            if(!visible(other) && !overlay(other,box))return false;
            try{
                const ref=new URL(other.getAttribute('href'),location.href);
                const match=ref.pathname.match(product);
                return !official(ref) || !match || match[1].toLowerCase()!==slug;
            }catch{return true;}
        }))continue;
        const lines=(box.innerText||'').split(/\n+/).map(str).filter(Boolean);
        const combined=lines.join(' ');
        if(!combined || combined.length>900)continue;
        // Get the card title from the accessible product link or adjacent title, never a page-wide heading.
        const pattern=/^(?:base game|基础游戏|主游戏|本体游戏)(?:\s+|$)/i;
        const label=lines.findIndex(l=>pattern.test(l));
        const isBase=label!==-1 || Array.from(box.querySelectorAll('span,div,p')).some(el=>visible(el) && /^(base game|基础游戏|主游戏|本体游戏)$/i.test(read(el)));
        const isOther=/(^|\s)(add-on|game demo|demo|subscription|bundle|试玩版|附加内容|订阅|捆绑包)(?:$|\s)/i.test(combined);
        if(!isBase && !isOther)continue;
        found++;
        entries.set(slug,null);
        if(!isBase || isOther)continue;
        const percent=/[-−–]\s*100\s*%/;
        const plainFree=/^(?:free|免费)\*?$/i;
        // The store also exposes a price breakdown on the group. Count each
        // representation separately so duplicated original prices don't look paid.
        const labels=Array.from(box.querySelectorAll('[aria-label]'))
            .filter(e=>visible(e) && !e.closest('button,a,[aria-hidden="true"]') &&
                (e.getAttribute('role')==='group' || e.getAttribute('data-testid')==='price'))
            .map(e=>str(e.getAttribute('aria-label')).normalize('NFKC')).filter(x=>x && x.length<240);
        const formatted=labels.filter(x=>/^(?:免费|free)\s*[,，]\s*(?:原价(?:为)?|original(?:ly)?(?: price)?(?: of)?|regular price)\s*[:：]?\s*/i.test(x) && percent.test(x));
        const priceText=[combined,...labels].join(' ').normalize('NFKC');
        const hundred=percent.test(priceText);
        const partial=/[-−–]\s*(?:[1-9]\d?)\s*%/.test(priceText);
        const currency=/(?:[$€£¥₹₽₩]|\b(?:USD|CNY|HKD|NZD|RMB|EUR|GBP|CAD|AUD|BRL)\b)\s*\d/i;
        const amounts=s=>(s.match(/(?:[$€£¥₹₽₩]|\b(?:USD|CNY|HKD|NZD|RMB|EUR|GBP|CAD|AUD|BRL)\b)\s*\d+(?:[.,]\d+)*|\d+(?:[.,]\d+)*\s*(?:元|€|£|\b(?:USD|CNY|EUR|GBP)\b)/gi)||[]).filter(x=>/[1-9]/.test(x));
        const counts=[combined.normalize('NFKC'),...labels].map(amounts);
        const nonzero=Math.max(...counts.map(x=>x.length));
        const paid=nonzero>0;
        // A struck-through price is valid for a full discount. Two nonzero amounts are ambiguous.
        if(hundred && (nonzero>1 || new Set(counts.flat().map(x=>x.replace(/\s/g,''))).size>1))continue;
        // Text ending in "Free" can be a title. Confirm a price line,
        // a visible price element or a 100%-discounted price suffix.
        const priceFree=lines.some(line=>{
            const s=line.normalize('NFKC');
            return plainFree.test(s) ||
                ((hundred || currency.test(s)) && /(?:^|[\s\d*%$¥€£])(free|免费)\*?$/i.test(s)) ||
                (pattern.test(s) && !paid && /^.+\s+(free|免费)\*?$/i.test(s.replace(pattern,'')));
        }) || Array.from(box.querySelectorAll('span,strong,div,p,[data-testid="price"]')).some(el=>visible(el) && plainFree.test(read(el))) ||
            formatted.some(x=>amounts(x).length===1) || labels.some(x=>plainFree.test(x));
        if(!priceFree || partial || (paid && !hundred)){
            if(paid && !hundred)normalPrice=true;
            continue;
        }
        if(job.deals && !hundred)continue;
        let title='';
        if(label>=0){
            title=lines[label].replace(pattern,'').trim() || lines[label+1] || '';
            if(hundred)title=title.split(percent)[0].trim();
            else if(lines.length===1)title=title.replace(/\s+(free|免费)\*?$/i,'').trim();
        }
        const linked = str(a.getAttribute('aria-label') || a.getAttribute('title') || read(a));
        if(linked && !pattern.test(linked) && !/\s(free|免费)$/i.test(linked) && linked.length<=210 &&
            (!title || title.includes(linked)))title=linked;
        const clean = read(Array.from(box.querySelectorAll('[data-testid="offer-title"],[data-testid="offer-card-title"],h2,h3,[role="heading"]')).find(visible));
        if(clean && clean.length<=210 && (!title || title.includes(clean)))title=clean;
        if(!title || title.length>210 || /^(free|免费|base game|基础游戏)$/i.test(title) ||
           /\b(dlc|demo|trial|weekend pass|free weekend|playtest|subscription|starter pack|soundtrack|pre-purchase|pre-register)\b|试玩|试用|限时畅玩|免费周末|订阅|预注册|原声带|附加内容/i.test(combined))continue;
        const pic=box.querySelector('img');
        const img=pic && (pic.currentSrc || pic.getAttribute('src') || pic.getAttribute('data-src'));
        entries.set(slug,{Title:title,Slug:slug,Image:img && img.length<=2048 && !/[\x00-\x1f\\]/.test(img) && /^https:\/\/cdn[0-9]?\.(epicgames|unrealengine)\.com\//.test(img)?img:null,
            Lang:/^zh-CN$/i.test(url.searchParams.get('lang')) || /^\/zh-CN\//i.test(url.pathname)?'zh-CN':'en-US',Discount:hundred,EndUtc:null});
    }
    if(found===0 || !entries.size)return null;
    const items=Array.from(entries.values()).filter(Boolean);
    if(job.deals && !items.length && !normalPrice)return null;
    if(!job.deals && !items.length)return null;
    if(!pages && entries.size>=38)hasNext=true;
    return {Items:items,Count:entries.size, More:hasNext && !(job.deals && normalPrice)};
})
