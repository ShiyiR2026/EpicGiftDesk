(function checkout(job, regionNotice, launcherNotice) {
  'use strict';
  try {
    const url = new URL(location.href);
    const store = url.origin === 'https://store.epicgames.com' &&
      /^\/(?:[a-z]{2}(?:-[a-z]{2})?\/)?purchase\/?$/i.test(url.pathname);
    const legacy = url.origin === 'https://www.epicgames.com' &&
      /^\/(?:(?:[a-z]{2}(?:-[a-z]{2})?\/)?store|store\/[a-z]{2}(?:-[a-z]{2})?)\/purchase\/?$/i.test(url.pathname);
    if ((!store && !legacy) || url.username || url.password) return 'WAIT';
    if (!job || !Array.isArray(job.titles) || !Number.isFinite(job.endMs) || job.review===true) return 'UNSAFE';

    const norm = s => String(s || '').replace(/™/g,'').normalize('NFKC').replace(/\s+/g, ' ').trim();
    const text = e => norm(e && e.innerText);
    const visible = e => e.getClientRects().length > 0 &&
      (!e.checkVisibility || e.checkVisibility({opacityProperty: true, visibilityProperty: true}));
    const query = (root, s) => Array.from(root.querySelectorAll(s)).filter(visible);
    const inner = list => list.filter(a => !list.some(b => a !== b && a.contains(b)));
    const root = document.querySelector('#purchase-app') || document.body;
    if (!root) return 'WAIT';
    const titleKey = s => norm(s).toLowerCase().replace(/[®©\u200B\u2060\uFEFF\uFE0E\uFE0F]/gu,'')
      .replace(/[‘’‛ʼ]/gu,"'").replace(/[“”]/gu,'"').trim().replace(/^《([^《》]+)》$/u,'$1').trim();
    const titles = job.titles.filter(t => typeof t === 'string').map(titleKey).filter(Boolean);
    const matchTitle = t => titles.includes(titleKey(t));
    const sent = Symbol.for('epic.freegames.order.sent');
    const lines = (root.innerText || '').split(/\r?\n/).map(norm);
    if (lines.some(t => /^(?:thanks? for your order|thank you for your (?:order|purchase)|感谢您(?:的订单|的订购|购买|的购买|下单))[\s!.。]*$/i.test(t)) &&
        (document[sent] || lines.some(matchTitle))) return 'THANKS';
    if (Date.now() >= job.endMs || !titles.length) return 'UNSAFE';

    // Never check a consent box or answer a challenge. Optional marketing stays off.
    const consent = /(?:\beula\b|accept (?:the )?(?:terms|agreement)|agree to|I agree|同意.{0,30}(条款|协议)|用户许可协议)/i;
    if (query(document, 'iframe[src*="captcha"],iframe[title*="captcha"],.payment-captcha,.h-captcha,.payment-eula,.payment-pin-code__input,[data-testid="eula"],[data-testid="age-gate"],input[type="password"]').length ||
        query(document, '[role="dialog"],dialog').some(d => consent.test(text(d))) ||
        lines.some(t => /(?:verify (?:your age|your identity|you are human)|enter your date of birth|confirm your age|security check|verification code|captcha|年龄验证|出生日期|安全验证|验证码|人机验证|请阅读并同意|请接受.{0,30}(协议|条款))/i.test(t))) return 'VERIFY';
    for (const box of root.querySelectorAll('input[type="checkbox"],[role="checkbox"]')) {
      const label = (box.labels && box.labels[0]) || box.closest('label') || box.parentElement;
      if (!visible(box) && (!label || !visible(label))) continue;
      const wording = text(label);
      if (box.checked || box.required || box.getAttribute('aria-required') === 'true' ||
          box.getAttribute('aria-checked') === 'true' || consent.test(wording) ||
          !/(?:marketing|promotional|newsletter|share my e-?mail|营销|促销|推广|分享.{0,10}(邮箱|邮件)|接收.{0,16}(资讯|消息))/i.test(wording)) return 'VERIFY';
    }
    const client=launcherNotice('checkout');
    if(client)return job.click ? 'UNSAFE' : client;
    if (document[sent]) return 'WAIT';
    const regional=regionNotice('checkout');
    if(regional)return job.click ? 'UNSAFE' : regional;
    const buttons = inner(query(root, 'button,[role="button"],.payment-order-confirm__btn')
      .filter(e => /^(?:place order|下单|提交订单|确认下单)$/i.test(text(e))));
    if (buttons.length > 1) return 'UNSAFE';
    const button = buttons[0];
    if (!button) return job.diagnose ? 'WAIT_ORDER_BUTTON' : 'WAIT';
    // Never use a link or a download target as the order confirmation control.
    if (button.closest('a') || button.hasAttribute?.('download') || button.hasAttribute?.('formaction')) return 'UNSAFE';
    if (button.disabled || button.matches(':disabled') || query(root, '.payment-loading--loading').length ||
        button.getAttribute('aria-disabled') === 'true' || button.getAttribute('aria-busy') === 'true') return job.diagnose ? 'WAIT_ORDER_DISABLED' : 'WAIT';
    if (query(root, '.payment-wallet,.payment-methods,.payment-balance,[data-testid="payment-method"],input[autocomplete^="cc-"],input[type="radio"]').length ||
        lines.some(t => !matchTitle(t) && /(?:wallet|balance|\bgift(?:ing)?\b|subscription|recurring|auto[- ]?renew|free trial|credit card|payment method|redeem|coupon|(?:use|apply|applied) (?:epic )?rewards|rewards applied|(?:qty|quantity|items?|数量|商品数)\s*[:x]?\s*(?!1\b)\d+|\b(?:[2-9]|\d{2,})\s*items\b|余额|钱包|礼物|赠送|订阅|续费|试用|支付方式|优惠券|代金券|抵扣|奖励金)/i.test(t))) return 'UNSAFE';

    // Require one identifiable line item. Newer checkout versions may only expose
    // the visible title plus a single quantity-namespace-offer tuple in the URL.
    const offers = url.searchParams.getAll('offers');
    if (offers.length > 1 || (offers.length && !/^1-[a-z0-9_]+-[a-z0-9_]+$/i.test(offers[0]))) return 'UNSAFE';
    for (const [key,value] of url.searchParams) {
      if (/^offers(?:\[.*\])?$/i.test(key) && key!=='offers') return 'UNSAFE';
      if (/^(?:fromCart|isGift|isSubscription|purchaseAsGift)$/i.test(key) && !/^(?:0|false)$/i.test(value.trim())) return 'UNSAFE';
    }
    // A zero total today does not cover a recurring commitment or a deferred charge.
    const later = /\b(?:billed (?:weekly|monthly|quarterly|annually|yearly)|renews? (?:at|for|on|automatically)|next (?:billing date|payment|charge)|pay later|trial (?:ends?|period)|per (?:week|month|year))\b|(?:每[周月年]|按[周月年])(?:扣款|付费|收费|支付|计费)|自动扣款|下次(?:扣费|扣款|付款)|先享后付|试用期满|試用|訂閱|自動續費/i;
    if (lines.some(t=>!matchTitle(t) && later.test(t))) return 'UNSAFE';
    const rows = inner(query(root, '.payment-item,.payment-product,.payment-offer,.payment-items__item,.payment-order__item,.payment-order-item,.payment-summary__item,[data-testid="order-item"],[data-testid="line-item"]'));
    const names = inner(query(root, '.payment-item__title,.payment-item__name,.payment-product__title,.payment-product__name,.payment-offer__title,.payment-offer__name,.payment-order-item__title,[data-testid="product-title"],[data-testid="order-item-name"],[data-testid="line-item-title"]'));
    if (rows.length > 1 || names.length > 1 || (!rows.length && !names.length && !offers.length)) return 'UNSAFE';
    if (names.length && !matchTitle(text(names[0]))) return 'UNSAFE';
    if (rows.length && names.length && !rows[0].contains(names[0])) return 'UNSAFE';
    const summary = rows[0] || root.querySelector('.payment-order-summary,.payment-summary,[data-testid="order-summary"]') || root;
    if (!names.length && !(summary.innerText || '').split(/\r?\n/).some(matchTitle) &&
        !query(summary, '*').some(e => matchTitle(text(e)))) return 'UNSAFE';

    // A subtotal, a struck-through list price or an unrelated "Free" is never proof.
    // Read the whole total row to catch conflicting prices and require one label.
    const total = /^(?:order total|total(?: due| price| amount)?|amount due|订单总额|订单总计|总金额|应付总额|应付金额|合\s*计|总\s*[计价额])\s*:?\s*(?=$|[\d¥$€£+-]|免费|free|人民币|CNY|RMB|USD|HKD|NZD|GBP|EUR|(?:US|NZ|HK|CA|AU|A)\$|CN¥)/i;
    const zero = /^(?:free|免费|(?:(?:US|NZ|HK|CA|AU|A)?\$|(?:CN)?¥|€|£|CNY|RMB|USD|HKD|NZD|EUR|GBP|人民币|USD\$|CNY¥|RMB¥)?0(?:[.,]0{1,2})?|0(?:[.,]0{1,2})?(?:元|CNY|RMB|USD|HKD|NZD|EUR|GBP|€|£))$/i;
    const labels = inner(query(root, '*').filter(e => total.test(text(e)) && !matchTitle(text(e))));
    if (labels.length !== 1) return 'UNSAFE';
    const label = labels[0];
    let row = label;
    while (row && row !== root && !text(row).replace(total, '')) row = row.parentElement;
    if (!row || !text(row).startsWith(text(label))) return 'UNSAFE';
    if (row === label && row.parentElement && row.parentElement !== root &&
        query(row.parentElement, '.payment-price__value,[data-testid="total-price"]').some(e => !row.contains(e))) return 'UNSAFE';
    const value = text(row).replace(total, '');
    if (!zero.test(value.replace(/\s+/g, ''))) return 'UNSAFE';
    const values = inner(query(row, '.payment-price__value,[data-testid="total-price"]'));
    if (values.length > 1 || (values.length && text(values[0]) !== value)) return 'UNSAFE';
    // In production, both read passes and the commit must refer to one checkout
    // document, URL, offer and button, even if the site replaces a same-title frame.
    // This transient marker never leaves the checkout document.
    if (job.ticket!==undefined) {
      const marker=Symbol.for('epic.freegames.order.review');
      if (typeof job.ticket!=='string' || !job.ticket) return 'UNSAFE';
      if (job.repeat===true || job.click===true) {
        const first=document[marker];
        if (!first || first.ticket!==job.ticket || first.href!==url.href || first.button!==button ||
            first.root!==root) return 'UNSAFE';
        if (job.click===true && !first.checked) return 'UNSAFE';
        first.checked=true;
      } else document[marker]={ticket:job.ticket,href:url.href,button,root,checked:false};
    }
    if (job.click !== true) return 'READY';
    if (Date.now() >= job.endMs || !button.isConnected || !visible(button)) return 'UNSAFE';
    document[sent] = true;
    button.click();
    return 'SENT';
  } catch (_) {
    return 'VERIFY';
  }
})
