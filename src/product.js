(function product(job, regionNotice, launcherNotice) {
    'use strict';
    if (location.origin !== 'https://store.epicgames.com' || window !== window.top) return 'WAIT';
    const path = location.pathname.match(/^\/(?:[a-z]{2}(?:-[a-z]{2,4})?\/)?p\/([a-z0-9][a-z0-9_-]{0,149})\/?$/i);
    if(job.noticeOnly){
        if(job.click || path || document.readyState==='loading')return 'WAIT';
        return regionNotice('redirect') || 'WAIT';
    }
    if (!path || (job.slug && path[1] !== job.slug)) return 'WAIT';
    const norm = s => (s || '').normalize('NFKC').toLowerCase().replace(/[®™©]/g,'').replace(/[‘’]/g,"'").replace(/\s+/g,' ').trim();
    const visible = el => el && el.getClientRects().length && getComputedStyle(el).visibility === 'visible' &&
        (!el.checkVisibility || el.checkVisibility({opacityProperty:true,visibilityProperty:true}));
    const find = (selector, base = document) => Array.from(base.querySelectorAll(selector)).filter(visible);
    const value = el => norm(el.innerText);
    // NFKC expands ™ to the letters TM, so remove trademark marks before normalization.
    const titleKey = s => typeof s !== 'string' ? '' : s.replace(/[®™©\u200B\u2060\uFEFF\uFE0E\uFE0F]/gu,'')
        .normalize('NFKC').toLowerCase().replace(/[‘’‛ʼ]/gu,"'").replace(/[“”]/gu,'"').replace(/\s+/gu,' ').trim()
        .replace(/^《([^《》]+)》$/u,'$1').trim();
    const aliases = new Set((Array.isArray(job.titles) ? job.titles : []).map(titleKey).filter(Boolean));
    const wait = code => job.diagnose ? code : 'WAIT';
    if (document.readyState === 'loading') return wait('WAIT_LOADING');
    const client=launcherNotice('product');
    if(client && !(client==='LAUNCHER' && job.checkOnly && job.behindPrompt))return client;
    // A gate can replace the entire product, including its title and its CTA.
    if (!job.checkOnly) {
        const gate = find('[role="dialog"], [role="alertdialog"], [aria-modal="true"], dialog[open], [data-testid="age-gate"], input[type="password"], iframe[src*="captcha"][title*="challenge"], iframe[src*="challenges.cloudflare.com"]');
        const notice = (document.body?.innerText || '').slice(0,3800);
        if (/too many requests|too many (?:free )?games|please slow down|rate limit exceeded|account is unable to download any more free games|领取.{0,10}达到上限|无法再.{0,10}免费游戏|请求过于频繁|操作过于频繁/i.test(notice)) return 'LIMIT';
        const regional=regionNotice('product');
        if(regional)return regional;
        if (gate.length || /(?:enter|provide|verify|confirm) your (?:date of birth|age|birthday)|verify (?:that )?you are (?:a )?human|checking your browser|security verification|请输入.{0,8}(?:出生日期|生日)|年龄验证|人机验证|验证您是人类|请先登录/i.test(notice)) return 'VERIFY';
        if (find('#webPurchaseContainer iframe,iframe[src*="/purchase"]').length) return 'CHECKOUT';
    }
    const ignored = 'nav,aside,footer,[role="navigation"],[role="complementary"],[role="dialog"],[aria-modal="true"],[aria-hidden="true"],[hidden],[inert],a[href],li,[data-testid="offer-card"],[data-testid="related-products"]';
    const candidates = [[],[],[]];
    for (const el of find('h1, [data-testid="pdp-title"]')) {
        if (el.closest(ignored)) continue;
        const specific = el.getAttribute('data-testid') === 'pdp-title';
        const inMain = !!el.closest('main, [role="main"]');
        if (!inMain && !specific && el.closest('header,[role="banner"]')) continue;
        const raw = (el.innerText || '').trim(), key = titleKey(raw);
        if (!key || raw.length > 210) continue;
        if (!specific && !aliases.has(key) &&
            /^(?:browse|discover|search store|epic games store|epic游戏商城|浏览|探索|搜索商店|loading|正在加载|加载中)\.*$/u.test(key)) continue;
        candidates[specific ? 0 : inMain ? 1 : 2].push({raw,key});
    }
    // A conflicting primary title must not be rescued by a secondary heading or recommendation.
    const group = candidates.find(items => items.length);
    if (!group) return wait('WAIT_TITLE');
    const matches = item => {
        if (aliases.has(item.key)) return true;
        // A bilingual heading may put the same product's two known names on separate lines.
        const lines = item.raw.split(/\r?\n/u).map(titleKey).filter(Boolean);
        return lines.length===2 && lines[0]!==lines[1] && lines.every(t=>aliases.has(t));
    };
    if (job.slug && (!aliases.size || !group.every(matches))) return 'MISMATCH';
    if (!job.slug && group.some(item=>item.key!==group[0].key)) return 'WAIT';
    const title = group[0].raw;
    const purchase = find('button[data-testid="purchase-cta-button"], a[data-testid="purchase-cta-button"], [data-testid="purchase-cta-button"] button');
    const acquire = /^(?:get|获取|领取|免費取得|取得|add to (?:my |your )?library|(?:添加至|添加到|加入)(?:我的)?(?:游戏)?库)$/i;
    const owned = /^(?:in (?:your )?library|已在库中|已在游戏库中|已拥有|库中|在库中|已在收藏库中|已擁有|已在遊戲庫中|已在收藏庫中)$/i;
    const primary = /^(buy now|立即购买|pre-purchase|预购)$/i;
    // A soundtrack and a season bundle may both use the purchase test id.
    // Include ordinary CTAs too, so a tagged add-on cannot hide a competing base game.
    const cart = /^(?:add to (?:the )?cart|in cart|view in cart|加入购物车|添加至购物车|已在购物车中|加入購物車)$/i;
    const fallback=find('main button, main [role="button"], aside button, aside [role="button"]').filter(e=>
        !purchase.includes(e) && (owned.test(value(e)) || primary.test(value(e)) || acquire.test(value(e))));
    const controls=purchase.concat(fallback);
    const direct=controls.filter(e=>!cart.test(value(e)));
    const base=/^(?:base game|基础游戏|本体游戏|主游戏|遊戲本體|基本遊戲)$/i;
    const extra=/^(?:add[- ]?on|dlc|bundle|demo|trial|subscription|soundtrack|season pass|expansion|original soundtrack|附加内容|附加內容|原声带|原聲帶|同捆包|捆绑包|組合包|试玩版|试玩|試玩版|订阅|訂閱|季票|扩展包)$/i;
    const secondary='[data-testid="related-products"],[data-testid="add-on-card"],[data-testid="bundle-card"],[data-testid="dlc-card"]';
    const offerCards='[data-testid="offer-card"],[data-testid="edition-card"]';
    const itemBoxes=offerCards+',article,[role="article"],li,[role="listitem"]';
    const edition=/^(?:edition|版本|游戏版本|遊戲版本)$/i;
    const titleMatches=s=>aliases.has(titleKey(s)) || titleKey(s)===group[0].key;
    const freeLabel=/^(?:-100%\s*(?:(?:us|hk|cn|nz|ca|au)?[$¥€£]?\s*\d+(?:[.,]\d+)*\s*(?:元|cny|usd|eur)?)?\s*)?(?:free|免费|免費)\*?$/i;
    // A product id from a different host cannot corroborate this game's identity.
    const linkedSlug=e=>{
        const href=e?.getAttribute?.('href')||'';
        if(!/\/p\//i.test(href.split(/[?#]/)[0]))return '';
        try{
            const url=new URL(href,location.origin+location.pathname);
            const ref=url.pathname.match(/^\/(?:[a-z]{2}(?:-[a-z]{2,4})?\/)?p\/([a-z0-9][a-z0-9_-]{0,149})\/?$/i);
            return url.origin===location.origin && !url.username && !url.password && ref?ref[1]:null;
        }catch{return null;}
    };
    const foreignProduct=e=>{const id=linkedSlug(e);return id!=='' && id!==path[1];};
    // Editions in an Epic carousel can mirror the base game's ownership button.
    // Only use an isolated card's own links. Never borrow a heading or price from a sibling.
    const cardFor=button=>{
        const box=button.closest?.(itemBoxes);
        if(!box || controls.some(other=>competes(button,other) && box.contains?.(other)))return null;
        const links=find('a[href*="/p/"]',box);
        const ids=new Set(links.map(linkedSlug));
        if(ids.size!==1 || ids.has(null) || ids.has(''))return null;
        const names=links.concat(find('[data-testid="offer-title"],[data-testid="edition-title"],[data-testid="product-title"]',box))
            .map(n=>n.innerText?.trim()).filter(Boolean);
        if(!names.length)return null;
        return {same:ids.has(path[1]) && names.every(titleMatches),
            other:!ids.has(path[1]) && names.every(s=>!titleMatches(s))};
    };
    // Epic may display Get and Add to Cart as sibling actions on the SAME offer.
    // A cart on a different item must still stop the upward search for labels.
    const competes=(button,other)=>other!==button &&
        !(cart.test(value(other)) && button.parentElement && button.parentElement===other.parentElement);
    const labelsFor = button => {
        const info={game:false,free:false,other:false,mismatch:false,restricted:false,conflict:false};
        const boundary=button.closest?.(secondary+','+itemBoxes);
        const boxIsExtra=!!button.closest?.(secondary);
        // Never cross another offer control, even one we later discard. This prevents
        // borrowing either the "Free" or the "Base Game" label from another item.
        for(let p=button.parentElement,i=0;p && p!==document.body && i<11;i++,p=p.parentElement){
            const section=p.innerText||'';
            if(section.length>1900 || controls.some(other=>competes(button,other) && p.contains?.(other)))break;
            const labels=section.split(/\n+/).map(norm).concat(find('span, strong, [data-testid="price"]',p).map(value));
            info.game=labels.some(s=>base.test(s));
            info.free=labels.some(s=>freeLabel.test(s));
            info.other=labels.some(s=>extra.test(s));
            info.edition=labels.some(s=>edition.test(s));
            info.restricted=labels.some(s=>/\b(free weekend|free trial|limited.time access|play free until|play for free until|trial ends|requires (?:a )?subscription|subscription required|free with (?:a )?subscription|renews automatically|billed monthly)\b|限时畅玩|免费周末|限时试玩|免费试玩|仅限订阅|试玩结束|需(?:要)?订阅|订阅后免费|自动续费|自动扣款/i.test(s));
            const names=find('[data-testid="product-title"],[data-testid="offer-title"],[data-testid="edition-title"]',p);
            info.mismatch=names.some(n=>!titleMatches(n.innerText))
                || foreignProduct(button.closest?.('a[href]')||button) || find('a[href*="/p/"]',p).some(foreignProduct);
            const prices=labels.filter(s=>/^(?:(?:us|hk|cn|nz|ca|au)?[$¥€£]|cny|usd|eur|rmb)\s*\d+(?:[.,]\d+)*$|^\d+(?:[.,]\d+)*\s*(?:元|cny|usd|eur|rmb)$/i.test(s));
            const nonzero=new Set(prices.filter(s=>/[1-9]/.test(s)));
            info.conflict=nonzero.size>1 || (nonzero.size===1 && !labels.some(s=>s==='-100%'));
            if(info.other || info.restricted || info.mismatch || info.game && info.free || p===boundary)break;
        }
        info.secondary=boxIsExtra || (info.other && !info.game);
        return info;
    };
    const offers=direct.map(button=>({button,info:labelsFor(button),card:cardFor(button)}));
    // An unlabelled or second base-game control remains ambiguous even if one is free.
    const buttons=offers.length>1?offers.filter(({button,info,card})=>
        !info.secondary && !(card?.other && !info.game && info.edition &&
            (owned.test(value(button)) || primary.test(value(button)) || acquire.test(value(button))))):offers;
    if(buttons.length>1){
        // Read-only exception: all remaining controls must explicitly say In Library.
        // There must be exactly one main base offer, separate from all product cards.
        // Never deduplicate Get/Buy buttons, even when two cards link to the same slug.
        const main=buttons.filter(({button,info,card})=>!card && info.game && !info.edition &&
            !button.closest?.(secondary+','+offerCards+',[inert]'));
        if(main.length===1 && buttons.every(item=>{
            const {button,info,card}=item;
            if(!owned.test(value(button)) || info.restricted || info.other)return false;
            if(item===main[0])return !info.mismatch;
            return card?.same && !info.mismatch || card?.other && !info.game;
        }))return 'OWNED';
    }
    if (buttons.length !== 1) return wait(buttons.length ? 'WAIT_MULTIPLE' : 'WAIT_BUTTON');
    const {button,info,card}=buttons[0], text=value(button);
    if (card || info.edition || button.closest?.(secondary+','+offerCards+',[inert]')) return wait('WAIT_BUTTON');
    if(info.other || info.restricted)return 'EXTRA';
    if(info.mismatch)return wait('WAIT_BUTTON');
    if (owned.test(text)){
        return info.game ? 'OWNED' : wait('WAIT_BASE');
    }
    if (job.checkOnly) return 'WAIT';
    const anchor=button.closest?.('a[href]') || button;
    const href=(anchor.getAttribute('href')||'').trim();
    for(const target of [href, button.getAttribute('formaction'), button.form?.getAttribute('action')]){
        if(!target)continue;
        try {
            const u=new URL(target,document.baseURI || location.origin+location.pathname);
            if (u.origin!==location.origin || u.protocol!=='https:' || u.username || u.password) return 'CLIENT_ONLY';
            const route=decodeURIComponent(u.pathname);
            if (/\/(?:download|install|launch|download-launcher)(?:\/|$)|\.(?:exe|msi|msix|msixbundle|appx|appxbundle|msp|appinstaller|dmg|pkg|apk)(?:\/|$)/i.test(route)) return 'CLIENT_ONLY';
        }catch{return 'CLIENT_ONLY';}
    }
    if (anchor.hasAttribute?.('download') || button.hasAttribute?.('download') ||
        /^(?:com\.epicgames\.launcher|epicgameslauncher|intent|ms-windows-store|javascript|data|blob):|\/(?:download|install|launch|download-launcher)(?:[/?#]|$)|\.(?:exe|msi|msix|msp|appinstaller|dmg|pkg|apk)(?:[/?#]|$)/i.test(href) ||
        /^(?:(?:open|launch|download|install|play now)(?: (?:in |the )?(?:epic games )?launcher)?|(?:打开|启动|安装|下载)(?:\s*epic\s*(?:games|游戏)?)?(?:客户端|启动器|游戏)?|立即游玩|开始游戏)$/i.test(text))return 'CLIENT_ONLY';
    if (/^(unavailable|not available|coming soon|pre-register|pre-purchase|play demo|free trial|不可用|即将推出|暂无供应|预注册|预购|试玩|免费试玩)$/i.test(text)) return 'BLOCKED';
    if (!acquire.test(text)) return primary.test(text) ? 'PAID' : wait('WAIT_BUTTON');
    if (button.disabled || button.getAttribute('aria-disabled') === 'true') return wait('WAIT_DISABLED');
    if (/(\b(dlc|demo|trial|subscription|free weekend|starter pack|soundtrack)\b|试玩|礼包|订阅|原声带|附加内容)/i.test(title)) return 'EXTRA';
    if (!info.free || !info.game || info.conflict) return wait(info.game ? 'WAIT_PRICE' : 'WAIT_BASE');
    if (job.inspect) return {slug:path[1],title:title};
    if (!job.slug || !Number.isFinite(job.endMs) || Date.now()+15000 >= job.endMs) return 'EXPIRED';
    if((job.review===true || job.signed===true) && find('#global-header a[href]').some(link=>{
        if(!/^(sign in|log in|登录|登入|登錄)$/i.test(value(link)))return false;
        try{
            const u=new URL(link.getAttribute('href'),location.origin+location.pathname);
            return u.origin===location.origin && /^\/(?:[a-z]{2}(?:-[a-z]{2,4})?\/)?login\/?$/i.test(u.pathname);
        }catch{return false;}
    }))return 'SIGNIN';
    if (job.review===true || job.click!==true) return 'READY';
    if (!button.isConnected || !visible(button)) return 'WAIT';
    button.click();
    return 'GET';
})
