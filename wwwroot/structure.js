// Describes the open page for building the Rahkaran link: tags, ids and button captions of every frame.
// People's data stays out: no cell text, no field values, and long numbers are masked.
(() => {
    const out = [], mask = s => s.replace(/[0-9۰-۹٠-٩]{4,}/g, '####').replace(/\s+/g, ' ').trim().slice(0, 200);
    const attrs = ['id', 'name', 'class', 'type', 'role', 'for', 'colspan', 'onclick', 'ondblclick', 'onchange', 'href', 'src'];
    const captions = 'th, label, button, a, legend, [role=button], [role=menuitem], [role=tab], .rgHeader, .rtbText, .rmText, .rtsTxt';
    const data = '.rgRow, .rgAltRow, tbody tr:not(:has(th)) td:not(:has(button, a, input, label)), [contenteditable], textarea, select';
    const walk = (node, depth) => {
        if (['SCRIPT', 'STYLE', 'LINK', 'META', 'svg'].includes(node.tagName)) return;
        const inData = node.closest(data), row = node.closest('.rgRow, .rgAltRow');
        // One data row is enough to know the columns.
        if (row === node && node.previousElementSibling?.matches('.rgRow, .rgAltRow')) return;
        let line = ' '.repeat(depth) + node.tagName.toLowerCase();
        for (const a of attrs) if (node.getAttribute(a)) line += ` ${a}="${mask(node.getAttribute(a).split('?')[0].replace(/https?:\/\/[^/]+/, '').replace(/[^\x00-\x7f]+/g, '~'))}"`;
        if (getComputedStyle(node).display === 'none') line += ' [hidden]';
        if (!inData && node.matches(captions)) line += ' :: ' + mask([...node.childNodes].filter(n => n.nodeType === 3).map(n => n.data).join(' '));
        if (node.matches('input[type=button], input[type=submit]')) line += ' :: ' + mask(node.value);
        out.push(line);
        for (const c of node.children) walk(c, depth + 1);
        if (/^I?FRAME$/.test(node.tagName)) page(node, depth + 1);
    };
    const page = (frame, depth) => {
        try {
            const w = frame ? frame.contentWindow : window;
            out.push(' '.repeat(depth) + '=== ' + w.location.pathname);
            for (const c of w.Sys?.Application?.getComponents?.() ?? []) out.push(' '.repeat(depth) + `component ${mask(c.get_id?.() ?? '')} ${w.Object.getType?.(c)?.getName?.() ?? ''}`);
            walk(w.document.body, depth);
        } catch (e) { out.push(' '.repeat(depth) + '=== closed frame'); }
    };
    page(null, 0);
    return out.join('\n');
})()
