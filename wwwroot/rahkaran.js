// Finds things in the Rahkaran pages for Rahkaran.cs. It never clicks or changes a value itself: the app sends real mouse and key input.
(() => {
    const wins = w => { try { return [w, ...Array.from(w.frames).flatMap(wins)].filter(x => x.document?.body); } catch { return []; } };
    const page = end => wins(window).filter(w => w.location.pathname.endsWith(end));
    const LIST = 'lstEntities_Grid_MasterTableView';
    const list = () => page('/List.aspx').find(w => w.document.querySelector(`[id^=${LIST}][id$=SgTextBox_EmployeeCode]`));
    const edits = () => page('/EmployeeStatutePages/Edit.aspx');
    const shown = e => !!e && e.getClientRects().length > 0 && getComputedStyle(e).visibility !== 'hidden' && (!e.ownerDocument.defaultView.frameElement || shown(e.ownerDocument.defaultView.frameElement));
    const busy = w => w.document.readyState !== 'complete' || !!w.Sys?.WebForms?.PageRequestManager?.getInstance?.()?.get_isInAsyncPostBack?.();
    const text = e => (e?.innerText ?? '').replace(/\s+/g, ' ').trim();
    const icon = (root, name) => [...root?.querySelectorAll('img.rtbIcon') ?? []].find(i => i.getAttribute('src').endsWith('/' + name) && !i.closest('.rtbDisabled'))?.closest('a');
    const notes = s => edits()[0]?.document.querySelector(`[id$=_grdAttachments${s}]`);
    const gridRows = () => [...notes('_radGrid_ctl00')?.querySelectorAll('.rgRow, .rgAltRow') ?? []].filter(shown);
    // The row being edited holds the grid's focus catcher.
    const newRow = () => notes('_radGrid')?.querySelector('[id^=__sgGridFocusCatcher]')?.closest('tr.rgRow, tr.rgAltRow') ?? gridRows().at(-1);
    const cells = r => [...r.cells].map(text);
    const files = () => wins(window).flatMap(w => [...w.document.querySelectorAll('input[type=file]')]);

    const find = {
        listTab: () => [...document.querySelectorAll('.tabs-strip .tabs > div')].find(d => d.querySelector('img')?.src.includes('EmployeeStatuteList')),
        code: () => list()?.document.querySelector(`[id^=${LIST}][id$=SgTextBox_EmployeeCode]`),
        row: i => list()?.document.querySelectorAll(`#${LIST} .rgRow, #${LIST} .rgAltRow`)[i]?.cells[2],
        notesTab: () => [...edits()[0]?.document.querySelectorAll('[id$=tbsExtensions] .rtsTxt') ?? []].find(t => text(t) === 'یادداشت')?.closest('a'),
        add: () => icon(notes('_tlbCommand'), 'Add.gif'),
        title: () => notes('_ClientTemplates_txtTitle'),
        titleCell: () => newRow()?.cells[1],
        fileCell: () => newRow()?.cells[2],
        upload: () => edits()[0]?.document.querySelector('a[href*="grdAttachments_ClientTemplates_fuAttachment"][href*=showUploadDialog]'),
        fileInput: () => files().find(shown),
        // The button that sends the chosen file, if the upload window has one.
        send: () => files().filter(f => f.files.length).flatMap(f => [...f.ownerDocument.querySelectorAll('input[type=submit], input[type=button], button, a')])
            .find(b => shown(b) && /^(ارسال|بارگذاری|بارگذاري|آپلود|تایید|تأیید|قبول|upload|ok|send)$/i.test((b.value || text(b)).trim())),
        save: () => icon(notes('_tlbCommand'), 'Save.gif'),
        reload: () => icon(edits()[0]?.document.querySelector('[id$=tlbMain]'), 'Reload.gif'),
        close: () => document.querySelector('.tabs-strip .tabs > .current > a'),
    };

    return {
        // Middle of the thing in page coordinates; null while it is absent, hidden or covered.
        point(name, arg) {
            const e = find[name](arg);
            if (!shown(e)) return null;
            e.scrollIntoView({ block: 'nearest', inline: 'nearest' });
            const r = e.getBoundingClientRect();
            let [x, y] = [r.left + r.width / 2, r.top + r.height / 2];
            for (let w = e.ownerDocument.defaultView; ; w = w.parent) {
                const hit = w.document.elementFromPoint(x, y), want = w === e.ownerDocument.defaultView ? e : null;
                if (want ? !(hit && (want.contains(hit) || hit.contains(want))) : false) return null;
                if (w === window) return { x, y };
                const f = w.frameElement, b = f.getBoundingClientRect(), up = w.parent.document;
                x += b.left + f.clientLeft; y += b.top + f.clientTop;
                // scrollIntoView stops at a fixed box, so the frame around it may still be out of view; the next try finds it.
                if (x < 0 || y < 0 || x >= w.parent.innerWidth || y >= w.parent.innerHeight) { w.parent.scrollBy(x - w.parent.innerWidth / 2, y - w.parent.innerHeight / 2); return null; }
                if (up.elementFromPoint(x, y) !== f) return null;
            }
        },
        shown: name => shown(find[name]()),
        state: () => ({ list: !!list(), listShown: shown(find.code()), edits: edits().length, login: !!document.getElementById('txtPassword') }),
        select(name) { find[name]().select(); },
        value: name => find[name]()?.value ?? null,
        markList() { const t = list().document.getElementById(LIST); for (const e of [t, ...t.rows]) e.__cc = 1; },
        rows() {
            const w = list(), t = w?.document.getElementById(LIST);
            if (!t || busy(w)) return null;
            const col = n => w.document.querySelector(`.rgFilterRow [id^=${LIST}][id$=${n}]`)?.closest('td').cellIndex ?? -1;
            const at = { name: col('SgTextBox_FullName'), code: col('SgTextBox_EmployeeCode'), number: col('SgTextBox_Number'), start: col('SgDatePicker_ApplyDate'), end: col('SgDatePicker_ExpiryDate') };
            const rows = [...t.querySelectorAll('.rgRow, .rgAltRow')];
            return { fresh: !t.__cc && !rows.some(r => r.__cc), columns: Object.values(at).every(i => i >= 0),
                rows: rows.map(r => Object.fromEntries(Object.entries(at).map(([k, i]) => [k, text(r.cells[i])]))) };
        },
        // The open order, or null while it loads.
        order() {
            const w = edits()[0], v = id => w.document.querySelector(`[id$=${id}]`)?.value ?? '';
            return !w || busy(w) || !w.document.querySelector('[id$=_txtNationalID]') ? null
                : { id: v('_txtNationalID'), number: v('_txtNumber'), start: v('_dtApplyDate_MaskedTextBox'), end: v('_dtExpiryDate_MaskedTextBox') };
        },
        markNotes() { notes('_radGrid_ctl00').__cc = 1; },
        // Texts of the attachment table, or null while it loads.
        attachments() {
            const w = edits()[0], t = notes('_radGrid_ctl00');
            return !w || busy(w) || !shown(t) ? null : { fresh: !t.__cc, rows: gridRows().map(cells) };
        },
        uploaded: () => text(notes('_ClientTemplates_fuAttachment_fileName')) || null,
        idle: () => edits().every(w => !busy(w)),
        mainShown: () => shown(edits()[0]?.document.querySelector('[id$=_txtNationalID]')),
    };
})()
