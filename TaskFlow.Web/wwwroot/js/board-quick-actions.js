(() => {
    const board = document.getElementById('kanban-board');
    if (!board) return;

    const backdrop = document.getElementById('task-editor-backdrop');
    const listPopover = document.getElementById('list-actions-popover');
    const toast = document.getElementById('board-action-toast');
    const modalElement = document.getElementById('taskDetailsModal');
    const modalContent = document.getElementById('task-details-content');
    const token = document.querySelector('#kanban-token input')?.value;
    if (modalElement && modalElement.parentElement !== document.body) document.body.appendChild(modalElement);
    const taskModal = modalElement && window.bootstrap
        ? bootstrap.Modal.getOrCreateInstance(modalElement, { backdrop: true, keyboard: true, focus: true })
        : null;
    let toolPopover = null;
    let toolPlaceholder = null;
    let toolAnchor = null;
    let activeEditor = null;
    let activeLane = null;
    let toastTimer;

    function showToast(message) {
        if (!toast) return;
        toast.textContent = message;
        toast.hidden = false;
        clearTimeout(toastTimer);
        toastTimer = setTimeout(() => { toast.hidden = true; }, 3200);
    }

    function showModalError(message, error) {
        if (error) console.error('Task Details modal action failed:', error);
        const content = modalContent?.querySelector('.task-modal-content');
        if (!content) {
            showToast(message);
            return;
        }
        let alert = content.querySelector('[data-modal-feedback]');
        if (!alert) {
            alert = document.createElement('div');
            alert.className = 'alert alert-danger m-0 mb-3';
            alert.setAttribute('role', 'alert');
            alert.dataset.modalFeedback = '';
            content.prepend(alert);
        }
        alert.textContent = message;
    }

    function clearModalError() {
        modalContent?.querySelector('[data-modal-feedback]')?.remove();
    }

    function extractResponseError(responseText) {
        if (!responseText) return '';
        const responseDocument = new DOMParser().parseFromString(responseText, 'text/html');
        return responseDocument.querySelector('.alert-danger, .validation-summary-errors, .field-validation-error')?.textContent.trim() || '';
    }

    async function postModalForm(form) {
        syncDescriptionForm(form);
        const descriptionValue = form.querySelector('textarea[name="Description"][data-description-source]')?.value;
        if (descriptionValue?.length > 5000) throw new Error('Description must be 5,000 characters or fewer, including formatting.');
        const body = new FormData(form);
        const requestToken = body.get('__RequestVerificationToken') || document.querySelector('#kanban-token input[name="__RequestVerificationToken"]')?.value;
        if (!requestToken) throw new Error('The security token is missing. Refresh the board and try again.');
        if (!body.has('__RequestVerificationToken')) body.append('__RequestVerificationToken', requestToken);
        const headers = { 'X-Requested-With': 'XMLHttpRequest' };
        if (requestToken) headers.RequestVerificationToken = requestToken;
        const response = await fetch(form.action, { method: 'POST', credentials: 'same-origin', body, headers });
        const responseText = await response.text();
        if (!response.ok || response.redirected && /\/(login|account)(\/|$)/i.test(new URL(response.url).pathname)) {
            throw new Error(extractResponseError(responseText) || `The request failed (${response.status}). Please try again.`);
        }
        const contentType = response.headers.get('content-type') || '';
        if (contentType.includes('application/json')) {
            const result = JSON.parse(responseText);
            if (result.success === false || result.error) throw new Error(result.error || 'The request could not be completed.');
        }
        const pageError = extractResponseError(responseText);
        if (pageError) throw new Error(pageError);
        return responseText;
    }

    function positionEditor() {
        if (!activeEditor) return;
        const { card, panel, actions } = activeEditor;
        const rect = card.getBoundingClientRect();
        const width = Math.min(272, window.innerWidth - 24);
        const left = Math.max(12, Math.min(rect.left, window.innerWidth - width - 12));
        const top = Math.max(12, Math.min(rect.top, window.innerHeight - Math.min(rect.height, window.innerHeight - 24) - 12));
        panel.style.width = `${width}px`;
        panel.style.maxWidth = `${width}px`;
        panel.style.height = 'auto';
        panel.style.minHeight = '0';
        panel.style.maxHeight = 'fit-content';
        panel.style.bottom = 'auto';
        panel.style.left = `${left}px`;
        panel.style.top = `${top}px`;

        const actionsWidth = Math.min(190, window.innerWidth - 24);
        const gap = 8;
        const right = rect.right + gap;
        actions.style.width = `${actionsWidth}px`;
        actions.style.alignSelf = 'flex-start';
        actions.style.left = right + actionsWidth <= window.innerWidth - 12
            ? `${right}px`
            : `${Math.max(12, rect.left - actionsWidth - gap)}px`;
        actions.style.top = `${Math.max(12, Math.min(rect.top, window.innerHeight - 100))}px`;
        actions.style.maxHeight = `${window.innerHeight - 24}px`;
    }

    function closeEditor() {
        if (!activeEditor) return;
        const { panel, placeholder } = activeEditor;
        panel.classList.remove('is-portal-open');
        panel.querySelector('.task-floating-actions')?.classList.remove('is-portal-actions');
        panel.hidden = true;
        if (placeholder.isConnected) {
            placeholder.parentNode.insertBefore(panel, placeholder);
            placeholder.remove();
        }
        backdrop.hidden = true;
        activeEditor = null;
    }

    function openEditor(trigger) {
        closeListPopover();
        closeEditor();
        const card = trigger.closest('.task-card');
        const panel = card?.querySelector('.task-card-quick-panel');
        if (!card || !panel) return;

        const placeholder = document.createComment('card editor portal');
        panel.parentNode.insertBefore(placeholder, panel);
        document.body.appendChild(panel);
        panel.hidden = false;
        panel.classList.add('is-portal-open');
        const actions = panel.querySelector('.task-floating-actions');
        actions?.classList.add('is-portal-actions');
        activeEditor = { card, panel, actions, placeholder };
        backdrop.hidden = false;
        positionEditor();
        panel.querySelector('.task-editor-title')?.focus();
        panel.querySelector('.task-editor-title')?.select();
    }

    function closeListPopover() {
        if (!listPopover || listPopover.hidden) return;
        listPopover.hidden = true;
        listPopover.removeAttribute('style');
        if (activeLane) {
            activeLane.querySelector('[data-list-actions-trigger]')?.setAttribute('aria-expanded', 'false');
        }
        activeLane = null;
    }

    async function loadTaskModal(taskUrl, section = '') {
        const url = new URL(taskUrl, window.location.href);
        url.searchParams.set('modal', 'true');
        url.hash = section;
        const response = await fetch(url, { credentials: 'same-origin', headers: { 'X-Requested-With': 'XMLHttpRequest' }, cache: 'no-store' });
        const responseText = await response.text();
        if (!response.ok || response.redirected && /\/(login|account)(\/|$)/i.test(new URL(response.url).pathname)) throw new Error(extractResponseError(responseText) || 'Task details could not be loaded.');
        window.TaskFlowMentions?.hide();
        modalContent.innerHTML = responseText;
        initializeDescriptionEditors(modalContent);
        window.TaskFlowMentions?.init(modalContent);
        return url.toString();
    }

    async function openTaskModal(taskUrl, section = '') {
        if (!taskModal || !modalContent || !taskUrl) return;
        closeEditor();
        closeListPopover();
        closeToolPopover();
        const wasVisible = modalElement.classList.contains('show');
        const modalHidden = wasVisible
            ? new Promise(resolve => modalElement.addEventListener('hidden.bs.modal', resolve, { once: true }))
            : Promise.resolve();
        if (wasVisible) taskModal.hide();
        modalContent.replaceChildren();
        try {
            await loadTaskModal(taskUrl, section);
            if (section) {
                const trigger = modalContent.querySelector(`[data-tool-trigger="${CSS.escape(section)}"]`);
                if (trigger) openToolPopover(trigger);
            }
        } catch (error) {
            console.error('Task details could not be loaded:', error);
            const message = document.createElement('p');
            message.className = 'alert alert-danger m-3';
            message.textContent = error.message || 'Task details could not be loaded.';
            modalContent.replaceChildren(message);
        }
        await modalHidden;
        taskModal.show();
    }

    const descriptionTags = new Set(['p', 'div', 'br', 'h3', 'blockquote', 'pre', 'code', 'strong', 'b', 'em', 'i', 'u', 's', 'ul', 'ol', 'li', 'a']);

    function escapeDescriptionText(value) {
        return String(value).replace(/[&<>"']/g, character => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[character]);
    }

    function sanitizeDescriptionHtml(html) {
        const parsed = new DOMParser().parseFromString(`<body>${html}</body>`, 'text/html');
        const output = document.createElement('div');
        const copySafeNode = (node, parent) => {
            if (node.nodeType === Node.TEXT_NODE) {
                parent.append(document.createTextNode(node.nodeValue || ''));
                return;
            }
            if (node.nodeType !== Node.ELEMENT_NODE) return;
            const tag = node.tagName.toLowerCase();
            if (['script', 'style', 'iframe', 'object', 'svg', 'math'].includes(tag)) return;
            if (!descriptionTags.has(tag)) {
                node.childNodes.forEach(child => copySafeNode(child, parent));
                return;
            }
            const safeElement = document.createElement(tag);
            if (tag === 'a') {
                const href = node.getAttribute('href') || '';
                try {
                    const url = new URL(href, window.location.origin);
                    if (url.protocol === 'http:' || url.protocol === 'https:') {
                        safeElement.href = url.href;
                        safeElement.target = '_blank';
                        safeElement.rel = 'noopener noreferrer';
                        safeElement.className = 'trello-link-pill';
                    }
                } catch {
                    // Invalid links are kept as plain text.
                }
            }
            node.childNodes.forEach(child => copySafeNode(child, safeElement));
            parent.append(safeElement);
        };
        parsed.body.childNodes.forEach(node => copySafeNode(node, output));
        return output.innerHTML;
    }

    function renderMarkdownDescription(markdown) {
        const lines = String(markdown).replace(/\r\n?/g, '\n').split('\n');
        const blocks = [];
        const inline = value => {
            const tokens = [];
            const hold = html => {
                tokens.push(html);
                return `\u0000${tokens.length - 1}\u0000`;
            };
            let text = escapeDescriptionText(value);
            text = text.replace(/`([^`]+)`/g, (match, code) => hold(`<code>${code}</code>`));
            text = text.replace(/\[([^\]]+)\]\((https?:\/\/[^)\s]+)\)/gi, (match, label, href) => hold(`<a href="${href}">${label}</a>`));
            text = text.replace(/(^|[\s(])(https?:\/\/[^\s<>()]+)/gi, (match, prefix, href) => {
                const cleanUrl = href.replace(/[.,!?;:]+$/, '');
                return `${prefix}${hold(`<a href="${cleanUrl}">${cleanUrl}</a>`)}${href.slice(cleanUrl.length)}`;
            });
            text = text.replace(/\*\*(.+?)\*\*/g, '<strong>$1</strong>');
            text = text.replace(/\*(.+?)\*/g, '<em>$1</em>');
            return text.replace(/\u0000(\d+)\u0000/g, (match, index) => tokens[Number(index)]);
        };
        const isBlockStart = line => /^#{1,3}\s+/.test(line) || /^>\s?/.test(line) || /^[-*]\s+/.test(line);

        for (let index = 0; index < lines.length;) {
            const line = lines[index];
            if (!line.trim()) {
                index++;
                continue;
            }
            const heading = line.match(/^#{1,3}\s+(.+)$/);
            if (heading) {
                blocks.push(`<h3>${inline(heading[1])}</h3>`);
                index++;
                continue;
            }
            if (/^>\s?/.test(line)) {
                const quote = [];
                while (index < lines.length && /^>\s?/.test(lines[index])) quote.push(lines[index++].replace(/^>\s?/, ''));
                blocks.push(`<blockquote><p>${quote.map(inline).join('<br>')}</p></blockquote>`);
                continue;
            }
            if (/^[-*]\s+/.test(line)) {
                const items = [];
                while (index < lines.length && /^[-*]\s+/.test(lines[index])) items.push(`<li>${inline(lines[index++].replace(/^[-*]\s+/, ''))}</li>`);
                blocks.push(`<ul>${items.join('')}</ul>`);
                continue;
            }
            const paragraph = [];
            while (index < lines.length && lines[index].trim() && !isBlockStart(lines[index])) paragraph.push(inline(lines[index++]));
            if (!paragraph.length) paragraph.push(inline(lines[index++]));
            blocks.push(`<p>${paragraph.join('<br>')}</p>`);
        }
        return blocks.join('');
    }

    function renderDescription(value) {
        const source = String(value || '');
        const containsFormattedHtml = /<\/?(?:p|div|br|h[1-6]|blockquote|pre|code|strong|b|em|i|u|s|ul|ol|li|a)\b/i.test(source);
        if (containsFormattedHtml) return sanitizeDescriptionHtml(source);
        const containsMarkdown = /^(?:#{1,3}\s+|>\s?|[-*]\s+)|\*\*.+?\*\*|\*.+?\*|`.+?`|\[[^\]]+\]\(https?:\/\/|https?:\/\//m.test(source);
        return sanitizeDescriptionHtml(containsMarkdown ? renderMarkdownDescription(source) : escapeDescriptionText(source));
    }

    function syncDescriptionForm(form) {
        const editor = form?.querySelector('[data-description-wysiwyg]');
        const source = form?.querySelector('textarea[name="Description"][data-description-source]');
        if (editor && source) source.value = sanitizeDescriptionHtml(editor.innerHTML);
    }

    function initializeDescriptionEditors(root) {
        root.querySelectorAll('.task-modal-description-form').forEach(form => {
            const source = form.querySelector('textarea[name="Description"][data-description-source]');
            const editor = form.querySelector('[data-description-wysiwyg]');
            const display = form.closest('.task-modal-description-body')?.querySelector('[data-description-rendered]');
            if (!source || !editor || !display) return;
            const formatted = renderDescription(source.defaultValue);
            editor.innerHTML = formatted;
            source.value = source.defaultValue;
            display.innerHTML = formatted;
            display.classList.toggle('is-empty', !source.defaultValue.trim());
            if (!source.defaultValue.trim()) display.textContent = 'Add a more detailed description...';
        });
    }

    function getDescriptionRange(editor) {
        const selection = window.getSelection();
        if (selection?.rangeCount && editor.contains(selection.anchorNode)) return selection.getRangeAt(0).cloneRange();
        const range = document.createRange();
        range.selectNodeContents(editor);
        range.collapse(false);
        return range;
    }

    function insertDescriptionLink(editor) {
        const range = getDescriptionRange(editor);
        const selectedText = range.toString();
        const promptedUrl = window.prompt('Enter a URL:');
        if (promptedUrl === null || !promptedUrl.trim()) return;
        const candidate = /^https?:\/\//i.test(promptedUrl.trim()) ? promptedUrl.trim() : `https://${promptedUrl.trim()}`;
        let url;
        try {
            url = new URL(candidate);
        } catch {
            showToast('Enter a valid HTTP or HTTPS URL.');
            return;
        }
        if (url.protocol !== 'http:' && url.protocol !== 'https:') {
            showToast('Enter a valid HTTP or HTTPS URL.');
            return;
        }
        const promptedLabel = window.prompt('Link text (optional):', selectedText || '');
        if (promptedLabel === null) return;
        const anchor = document.createElement('a');
        anchor.href = url.href;
        anchor.target = '_blank';
        anchor.rel = 'noopener noreferrer';
        anchor.className = 'trello-link-pill';
        anchor.textContent = promptedLabel.trim() || selectedText || url.href;
        range.deleteContents();
        range.insertNode(anchor);
        range.setStartAfter(anchor);
        range.collapse(true);
        const selection = window.getSelection();
        selection.removeAllRanges();
        selection.addRange(range);
        editor.focus();
    }

    function insertDescriptionBlock(editor, kind) {
        const range = getDescriptionRange(editor);
        const selected = range.toString();
        let html;
        if (kind === 'code') {
            html = `<pre><code>${escapeDescriptionText(selected)}</code></pre>`;
        } else {
            const contents = document.createElement('div');
            contents.append(range.cloneContents());
            const safeContents = sanitizeDescriptionHtml(contents.innerHTML);
            html = `<blockquote>${safeContents || '<p><br></p>'}</blockquote>`;
        }
        editor.focus();
        document.execCommand('insertHTML', false, html);
        syncDescriptionForm(editor.closest('.task-modal-description-form'));
    }

    function closeToolPopover() {
        if (!toolPopover) return;
        toolPopover.hidden = true;
        toolPopover.classList.remove('is-open');
        if (toolPlaceholder?.isConnected) {
            toolPlaceholder.parentNode.insertBefore(toolPopover, toolPlaceholder);
            toolPlaceholder.remove();
        }
        toolPopover = null;
        toolPlaceholder = null;
        toolAnchor = null;
    }

    function positionToolPopover() {
        if (!toolPopover || !toolAnchor) return;
        const rect = toolAnchor.getBoundingClientRect();
        const dialog = modalElement.querySelector('.modal-dialog')?.getBoundingClientRect();
        const minLeft = Math.max(12, (dialog?.left ?? 0) + 12);
        const maxRight = Math.min(window.innerWidth - 12, (dialog?.right ?? window.innerWidth) - 12);
        const width = Math.max(0, Math.min(320, maxRight - minLeft));
        const maxHeight = Math.max(0, Math.min(520, window.innerHeight * .75, (dialog?.height ?? window.innerHeight) - 24));
        const left = Math.max(minLeft, Math.min(rect.right - width, maxRight - width));
        const minTop = Math.max(12, (dialog?.top ?? 0) + 12);
        const maxBottom = Math.min(window.innerHeight - 12, (dialog?.bottom ?? window.innerHeight) - 12);
        toolPopover.style.width = `${width}px`;
        toolPopover.style.maxHeight = `${maxHeight}px`;
        const height = Math.min(toolPopover.offsetHeight, maxHeight);
        const below = rect.bottom + 8;
        const preferredTop = below + height <= maxBottom ? below : rect.top - height - 8;
        toolPopover.style.left = `${left}px`;
        toolPopover.style.top = `${Math.max(minTop, Math.min(preferredTop, maxBottom - height))}px`;
    }

    function openToolPopover(trigger) {
        closeToolPopover();
        const content = trigger.closest('.task-modal-content');
        const popover = content?.querySelector('[data-task-tool-popover]');
        const panel = popover?.querySelector(`[data-tool-panel="${trigger.dataset.toolTrigger}"]`);
        if (!popover || !panel) return;
        panel.hidden = false;
        popover.querySelectorAll('[data-tool-panel]').forEach(item => { if (item !== panel) item.hidden = true; });
        popover.querySelector('[data-tool-title]').textContent = trigger.textContent.trim();
        toolPlaceholder = document.createComment('task tool portal');
        popover.parentNode.insertBefore(toolPlaceholder, popover);
        modalElement.appendChild(popover);
        popover.hidden = false;
        popover.classList.add('is-open');
        toolPopover = popover;
        toolAnchor = trigger;
        positionToolPopover();
        popover.querySelector('input:not([type="hidden"]), textarea, button')?.focus();
    }

    async function refreshTaskModal(restoreTool = '') {
        const taskUrl = modalContent.querySelector('.task-modal-content')?.dataset.taskUrl;
        if (!taskUrl) return;
        closeToolPopover();
        await loadTaskModal(taskUrl);
        if (restoreTool) {
            const trigger = modalContent.querySelector(`[data-tool-trigger="${restoreTool}"]`);
            if (trigger) openToolPopover(trigger);
        }
    }

    async function refreshBoardCard(taskId) {
        const response = await fetch(window.location.href, { credentials: 'same-origin', cache: 'no-store' });
        if (!response.ok) throw new Error('The board card could not be refreshed.');
        const parsed = new DOMParser().parseFromString(await response.text(), 'text/html');
        const updated = parsed.querySelector(`.kanban-card[data-task-id="${CSS.escape(taskId)}"]`);
        const current = board.querySelector(`.kanban-card[data-task-id="${CSS.escape(taskId)}"]`);
        if (updated && current) current.replaceWith(updated);
    }

    function requestConfirmation(message) {
        return window.confirm(message);
    }

    async function moveAllCards(lane, targetLane) {
        const cards = Array.from(lane.querySelectorAll('.kanban-card'));
        if (cards.length === 0) {
            showToast('This list has no cards to move.');
            return;
        }
        let targetIndex = targetLane.querySelectorAll('.kanban-card').length;
        try {
            if (!token) throw new Error('The security token is missing. Refresh the board and try again.');
            for (const card of cards) {
                const response = await fetch(board.dataset.moveUrl, {
                    method: 'POST',
                    credentials: 'same-origin',
                    headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': token },
                    body: JSON.stringify({ taskId: card.dataset.taskId, targetColumnId: targetLane.dataset.boardColumn, targetIndex })
                });
                const result = await response.json().catch(() => ({}));
                if (!response.ok || result.success !== true) {
                    throw new Error(result.error || `Could not move card “${card.dataset.archiveTitle}”.`);
                }
                targetIndex++;
            }
        } catch (error) {
            console.error('Moving all cards failed:', error);
            showToast(`${error.message || 'A card could not be moved.'} Refreshing the board.`);
            setTimeout(() => window.location.reload(), 1400);
            return;
        }
        window.location.reload();
    }

    async function archiveAllCards(lane) {
        let archivedCount = 0;
        for (const card of Array.from(lane.querySelectorAll('.kanban-card'))) {
            const archiveForm = Array.from(card.querySelectorAll('form')).find(item => item.action.includes('/Task/Archive'));
            if (!archiveForm) continue;
            const formData = new FormData(archiveForm);
            const archiveToken = formData.get('__RequestVerificationToken') || token;
            if (!archiveToken) throw new Error('The security token is missing. Refresh the board and try again.');
            const response = await fetch(archiveForm.action, {
                method: 'POST', credentials: 'same-origin', body: formData,
                headers: archiveToken ? { 'RequestVerificationToken': archiveToken, 'X-Requested-With': 'XMLHttpRequest' } : { 'X-Requested-With': 'XMLHttpRequest' }
            });
            if (!response.ok || response.redirected && new URL(response.url).pathname.toLowerCase().includes('/account/')) {
                throw new Error(`Could not archive card “${card.dataset.archiveTitle}”.`);
            }
            archivedCount++;
        }
        if (archivedCount === 0) {
            showToast('There are no cards in this list that you can archive.');
            return;
        }
        const totalCards = lane.querySelectorAll('.kanban-card').length;
        if (archivedCount < totalCards) {
            showToast(`Archived ${archivedCount} of ${totalCards} cards you can access.`);
            setTimeout(() => window.location.reload(), 1200);
            return;
        }
        window.location.reload();
    }

    function moveList(lane) {
        const lanes = Array.from(board.querySelectorAll('.board-lane'));
        const currentPosition = lanes.indexOf(lane) + 1;
        const requested = Number(window.prompt(`Move “${lane.dataset.columnName}” to position (1-${lanes.length}):`, String(currentPosition)));
        if (!Number.isInteger(requested) || requested < 1 || requested > lanes.length || requested === currentPosition) return;
        const orderedIds = lanes.map(item => item.dataset.boardColumn);
        const [columnId] = orderedIds.splice(currentPosition - 1, 1);
        orderedIds.splice(requested - 1, 0, columnId);
        const form = document.createElement('form');
        form.method = 'post';
        form.action = board.dataset.reorderUrl;
        const addInput = (name, value) => {
            const input = document.createElement('input');
            input.type = 'hidden';
            input.name = name;
            input.value = value;
            form.appendChild(input);
        };
        addInput('__RequestVerificationToken', token);
        orderedIds.forEach(id => addInput('orderedColumnIds', id));
        document.body.appendChild(form);
        form.submit();
    }

    function showListPopover(trigger) {
        closeEditor();
        closeListPopover();
        activeLane = trigger.closest('.board-lane');
        if (!activeLane || !listPopover) return;
        const rect = trigger.getBoundingClientRect();
        listPopover.hidden = false;
        listPopover.style.left = `${Math.max(12, Math.min(rect.right - 280, window.innerWidth - 292))}px`;
        listPopover.style.top = `${Math.min(rect.bottom + 8, window.innerHeight - listPopover.offsetHeight - 12)}px`;
        trigger.setAttribute('aria-expanded', 'true');
    }

    board.addEventListener('click', event => {
        const editTrigger = event.target.closest('.task-quick-edit-trigger');
        if (editTrigger) {
            event.preventDefault();
            event.stopPropagation();
            openEditor(editTrigger);
            return;
        }

        const listTrigger = event.target.closest('[data-list-actions-trigger]');
        if (listTrigger) {
            event.preventDefault();
            showListPopover(listTrigger);
            return;
        }

        const addTrigger = event.target.closest('.quick-add-trigger');
        if (addTrigger && addTrigger.tagName === 'BUTTON') {
            const form = addTrigger.nextElementSibling;
            if (!form?.classList.contains('quick-add-form')) return;
            event.preventDefault();
            addTrigger.hidden = true;
            form.hidden = false;
            form.querySelector('textarea')?.focus();
            return;
        }

        if (event.target.closest('.quick-add-cancel')) {
            const form = event.target.closest('.quick-add-form');
            if (!form) return;
            form.reset();
            form.hidden = true;
            form.previousElementSibling.hidden = false;
            return;
        }

        const taskLink = event.target.closest('[data-task-modal]');
        if (taskLink) {
            event.preventDefault();
            openTaskModal(taskLink.dataset.taskModalUrl || taskLink.href);
        }
    });

    document.addEventListener('click', async event => {
        if (event.target === backdrop) {
            closeEditor();
            return;
        }

        const editorAction = event.target.closest('.task-floating-actions [data-editor-section]');
        if (editorAction) {
            event.preventDefault();
            const url = editorAction.dataset.taskModalUrl || activeEditor?.panel.querySelector('[data-task-modal-url]')?.dataset.taskModalUrl;
            openTaskModal(url, editorAction.dataset.editorSection || '');
            return;
        }

        const copyLink = event.target.closest('[data-copy-task-link]');
        if (copyLink) {
            try {
                await navigator.clipboard.writeText(new URL(copyLink.dataset.copyTaskLink, window.location.href).href);
                showToast('Card link copied.');
            } catch {
                showToast('Could not access the clipboard. Copy the card URL from the address bar.');
            }
            return;
        }

        const moveButton = event.target.closest('[data-editor-move]');
        if (moveButton && activeEditor) {
            const taskUrl = activeEditor.panel.querySelector('[data-task-modal-url]')?.dataset.taskModalUrl;
            openTaskModal(taskUrl, 'move');
            return;
        }

        if (event.target.closest('.list-actions-close')) {
            closeListPopover();
            return;
        }

        const listAction = event.target.closest('[data-list-action]');
        if (listAction && activeLane) {
            const lane = activeLane;
            closeListPopover();
            try {
                switch (listAction.dataset.listAction) {
                    case 'add': {
                        const addTrigger = lane.querySelector('.quick-add-trigger');
                        if (addTrigger) addTrigger.click();
                        else showToast('You do not have permission to add tasks to this list.');
                        break;
                    }
                    case 'move':
                        moveList(lane);
                        break;
                    case 'move-cards': {
                        const lanes = Array.from(board.querySelectorAll('.board-lane')).filter(item => item !== lane);
                        if (!lanes.length) return;
                        const choices = lanes.map((item, index) => `${index + 1}. ${item.dataset.columnName}`).join('\n');
                        const choice = Number(window.prompt(`Move all cards to which list?\n${choices}`));
                        if (!Number.isInteger(choice) || choice < 1 || choice > lanes.length) return;
                        await moveAllCards(lane, lanes[choice - 1]);
                        break;
                    }
                    case 'archive-cards':
                        if (requestConfirmation(`Archive all ${lane.querySelectorAll('.kanban-card').length} cards in “${lane.dataset.columnName}”?`)) {
                            await archiveAllCards(lane);
                        }
                        break;
                    case 'copy':
                        showToast('Copy list is not available because this board has no list-copy endpoint.');
                        break;
                    case 'archive-list': {
                        if (!requestConfirmation(`Archive the “${lane.dataset.columnName}” column? Its tasks will remain saved.`)) break;
                        const columnInput = document.getElementById('archive-column-id');
                        if (columnInput) {
                            columnInput.value = lane.dataset.boardColumn;
                            document.getElementById('archive-column-form')?.requestSubmit();
                        }
                        break;
                    }
                }
            } catch (error) {
                console.error('Board list action failed:', error);
                showToast(error.message || 'The list action could not be completed.');
            }
            return;
        }

        if (listPopover && !listPopover.hidden && !listPopover.contains(event.target) && !event.target.closest('[data-list-actions-trigger]')) {
            closeListPopover();
        }
        if (activeEditor && !activeEditor.panel.contains(event.target) && !event.target.closest('.task-quick-edit-trigger')) {
            closeEditor();
        }
    });

    backdrop?.addEventListener('click', closeEditor);
    document.addEventListener('keydown', event => {
        if (event.key === 'Escape') {
            closeEditor();
            closeListPopover();
        }
    });
    window.addEventListener('resize', () => {
        positionEditor();
        if (activeLane) showListPopover(activeLane.querySelector('[data-list-actions-trigger]'));
    });
    window.addEventListener('scroll', () => { positionEditor(); positionToolPopover(); }, true);
    window.addEventListener('resize', positionToolPopover);

    document.addEventListener('mousedown', event => {
        if (event.target.closest('.task-modal-description-toolbar button')) event.preventDefault();
    });

    document.addEventListener('click', event => {
        if (!modalElement?.contains(event.target)) return;
        const close = event.target.closest('[data-task-modal-close]');
        if (close) { closeToolPopover(); taskModal?.hide(); return; }
        const titleEdit = event.target.closest('[data-title-edit]');
        if (titleEdit) {
            const root = titleEdit.closest('.task-modal-content');
            const titleForm = root?.querySelector('.task-modal-title-form');
            if (titleForm) {
                titleEdit.hidden = true;
                titleForm.hidden = false;
                titleForm.querySelector('.task-modal-title-input')?.focus();
            }
            return;
        }
        const titleCancel = event.target.closest('[data-title-cancel]');
        if (titleCancel) {
            const titleForm = titleCancel.closest('.task-modal-title-form');
            const titleInput = titleForm?.querySelector('.task-modal-title-input');
            const root = titleForm?.closest('.task-modal-content');
            if (titleInput) titleInput.value = titleInput.defaultValue;
            titleForm?.querySelectorAll('[data-title-control]').forEach(control => { control.hidden = true; });
            titleForm.hidden = true;
            const titleDisplay = root?.querySelector('[data-title-edit]');
            if (titleDisplay) titleDisplay.hidden = false;
            return;
        }
        const toolTrigger = event.target.closest('[data-tool-trigger]');
        if (toolTrigger) { openToolPopover(toolTrigger); return; }
        if (event.target.closest('[data-tool-close]')) { closeToolPopover(); return; }
        const descriptionCollapse = event.target.closest('[data-description-collapse]');
        if (descriptionCollapse) {
            const body = document.getElementById(descriptionCollapse.getAttribute('aria-controls'));
            if (body) {
                body.hidden = !body.hidden;
                const expanded = !body.hidden;
                descriptionCollapse.setAttribute('aria-expanded', String(expanded));
                descriptionCollapse.setAttribute('aria-label', `${expanded ? 'Collapse' : 'Expand'} description`);
                descriptionCollapse.querySelector('i')?.classList.toggle('bi-chevron-down', expanded);
                descriptionCollapse.querySelector('i')?.classList.toggle('bi-chevron-right', !expanded);
            }
            return;
        }
        const formatHelp = event.target.closest('[data-description-format-help]');
        if (formatHelp) {
            const form = formatHelp.closest('.task-modal-description-form');
            const cheatsheet = form?.querySelector('[data-description-cheatsheet]');
            if (cheatsheet) {
                cheatsheet.hidden = !cheatsheet.hidden;
                form.querySelectorAll('[data-description-format-help]').forEach(button => button.setAttribute('aria-expanded', String(!cheatsheet.hidden)));
            }
            return;
        }
        const formatMenuToggle = event.target.closest('[data-description-format-menu]');
        if (formatMenuToggle) {
            const menu = formatMenuToggle.closest('.task-modal-description-more')?.querySelector('[data-description-format-menu-items]');
            if (menu) {
                menu.hidden = !menu.hidden;
                formatMenuToggle.setAttribute('aria-expanded', String(!menu.hidden));
            }
            return;
        }
        const formatButton = event.target.closest('[data-description-format]');
        if (formatButton) {
            const form = formatButton.closest('.task-modal-description-form');
            const editor = form?.querySelector('[data-description-wysiwyg]');
            if (editor) {
                const action = formatButton.dataset.descriptionFormat;
                if (action === 'bold') document.execCommand('bold');
                else if (action === 'italic') document.execCommand('italic');
                else if (action === 'list') document.execCommand('insertUnorderedList');
                else if (action === 'heading') {
                    const block = window.getSelection()?.anchorNode?.parentElement?.closest('h3');
                    document.execCommand('formatBlock', false, block ? 'P' : 'H3');
                } else if (action === 'link') insertDescriptionLink(editor);
                else if (action === 'code' || action === 'quote') insertDescriptionBlock(editor, action);
                syncDescriptionForm(form);
                const menu = formatButton.closest('[data-description-format-menu-items]');
                if (menu) {
                    menu.hidden = true;
                    form.querySelector('[data-description-format-menu]')?.setAttribute('aria-expanded', 'false');
                }
            }
            return;
        }
        if (event.target.closest('[data-description-edit]')) {
            const content = event.target.closest('.task-modal-content');
            const form = content.querySelector('.task-modal-description-form');
            const source = form.querySelector('textarea[name="Description"][data-description-source]');
            const editor = form.querySelector('[data-description-wysiwyg]');
            const descriptionBody = content.querySelector('.task-modal-description-body');
            if (descriptionBody) descriptionBody.hidden = false;
            const collapseButton = content.querySelector('[data-description-collapse]');
            if (collapseButton) {
                collapseButton.setAttribute('aria-expanded', 'true');
                collapseButton.setAttribute('aria-label', 'Collapse description');
                collapseButton.querySelector('i')?.classList.replace('bi-chevron-right', 'bi-chevron-down');
            }
            content.querySelector('[data-description-display]').hidden = true;
            const editButton = content.querySelector('.task-modal-description-edit');
            if (editButton) editButton.hidden = true;
            form.hidden = false;
            source.value = source.defaultValue;
            editor.innerHTML = renderDescription(source.defaultValue);
            editor.focus();
            return;
        }
        if (event.target.closest('[data-description-cancel]')) {
            const content = event.target.closest('.task-modal-content');
            const form = content.querySelector('.task-modal-description-form');
            const source = form.querySelector('textarea[name="Description"][data-description-source]');
            const editor = form.querySelector('[data-description-wysiwyg]');
            source.value = source.defaultValue;
            editor.innerHTML = renderDescription(source.defaultValue);
            form.hidden = true;
            content.querySelector('[data-description-display]').hidden = false;
            const editButton = content.querySelector('.task-modal-description-edit');
            if (editButton) editButton.hidden = false;
            form.querySelector('[data-description-cheatsheet]').hidden = true;
            form.querySelectorAll('[data-description-format-help]').forEach(button => button.setAttribute('aria-expanded', 'false'));
            return;
        }
    });

    document.addEventListener('input', event => {
        const editor = event.target.closest('.task-modal-description-form [data-description-wysiwyg]');
        if (!editor || !modalElement?.contains(editor)) return;
        syncDescriptionForm(editor.closest('.task-modal-description-form'));
    });

    document.addEventListener('focusin', event => {
        if (!modalElement?.contains(event.target)) return;
        const titleInput = event.target.closest('.task-modal-title-input');
        if (!titleInput) return;
        titleInput.closest('.task-modal-title-form')?.querySelectorAll('[data-title-control]').forEach(control => { control.hidden = false; });
    });

    document.addEventListener('submit', async event => {
        const submittedForm = event.target.closest('form');
        if (!submittedForm) return;
        const isMoveForm = submittedForm.matches('[data-task-move-form]');
        if (isMoveForm && !modalElement?.contains(submittedForm)) return;
        const form = submittedForm.matches('form[data-async-task-form]') ? submittedForm : null;
        const inModal = !!form && !!modalElement?.contains(form);
        const inQuickEditor = !!form && !!form.closest('.task-inline-title-form');
        if (!isMoveForm && (!form || (!inModal && !inQuickEditor))) return;
        if (form.matches('.task-modal-description-form')) syncDescriptionForm(form);
        const moveForm = isMoveForm ? submittedForm : null;
        if (moveForm) {
            event.preventDefault();
            event.stopImmediatePropagation();
            const taskId = moveForm.querySelector('[name="TaskId"]')?.value
                || modalContent?.querySelector('.task-modal-content')?.dataset.taskId;
            const targetColumnId = moveForm.querySelector('[name="TargetColumnId"], [name="targetColumnId"]')?.value;
            const moveUrl = moveForm.dataset.moveUrl || board.dataset.moveUrl || '/Board/MoveTask';
            const requestToken = moveForm.querySelector('input[name="__RequestVerificationToken"]')?.value || token;
            const submitButton = event.submitter || moveForm.querySelector('button[type="submit"]');

            if (!taskId || !targetColumnId) {
                showModalError('Missing task or destination list.');
                return;
            }
            if (submitButton) submitButton.disabled = true;

            try {
                const response = await fetch(moveUrl, {
                    method: 'POST',
                    credentials: 'same-origin',
                    headers: {
                        'Content-Type': 'application/json',
                        'RequestVerificationToken': requestToken || '',
                        'X-Requested-With': 'XMLHttpRequest'
                    },
                    body: JSON.stringify({
                        taskId: taskId,
                        targetColumnId: targetColumnId,
                        targetIndex: 0
                    })
                });
                const result = await response.json().catch(() => ({}));
                if (!response.ok || result.success === false) {
                    throw new Error(result.error || `The card could not be moved (${response.status}).`);
                }
                window.location.reload();
            } catch (error) {
                showModalError(error.message || 'The card could not be moved.', error);
                if (submitButton) submitButton.disabled = false;
            }
            return;
        }

        event.preventDefault();
        const content = form.closest('.task-modal-content');
        const taskId = content?.dataset.taskId || form.querySelector('[name="Id"], [name="TaskId"]')?.value;
        const restoreTool = form.closest('[data-tool-panel]')?.dataset.toolPanel || '';
        const commentText = form.matches('.task-modal-comment-form') ? form.querySelector('[name="content"]')?.value.trim() : '';
        let pendingComment = null;
        if (commentText && content) {
            pendingComment = document.createElement('article');
            pendingComment.className = 'task-modal-comment task-modal-comment-pending';
            const status = document.createElement('strong');
            status.textContent = 'Sending…';
            const paragraph = document.createElement('p');
            paragraph.textContent = commentText;
            pendingComment.append(status, paragraph);
            form.before(pendingComment);
        }
        clearModalError();
        const submitButtons = Array.from(form.querySelectorAll('button[type="submit"], input[type="submit"]'));
        submitButtons.forEach(button => { button.disabled = true; });
        try {
            await postModalForm(form);
            if (inQuickEditor) {
                closeEditor();
                try {
                    await refreshBoardCard(taskId);
                } catch (error) {
                    console.error('Quick editor save succeeded but the board card refresh failed:', error);
                    showToast('Saved, but the board card could not be refreshed.');
                }
                showToast('Card updated.');
                return;
            }
            let refreshWarning = null;
            try {
                await refreshBoardCard(taskId);
            } catch (error) {
                refreshWarning = error;
            }
            try {
                await refreshTaskModal(restoreTool);
            } catch (error) {
                showModalError('Saved, but task details could not be refreshed.', error);
            }
            if (refreshWarning) showModalError('Saved, but the board card could not be refreshed.', refreshWarning);
        } catch (error) {
            pendingComment?.remove();
            showModalError(error.message || 'The update could not be saved.', error);
            submitButtons.forEach(button => { button.disabled = false; });
        }
    });

    document.addEventListener('click', event => {
        if (toolPopover && !toolPopover.contains(event.target) && !event.target.closest('[data-tool-trigger]')) closeToolPopover();
    });

    modalElement?.addEventListener('keydown', event => {
        if (event.key === 'Escape' && toolPopover) {
            event.preventDefault();
            event.stopImmediatePropagation();
            closeToolPopover();
        }
    }, true);
    modalElement?.addEventListener('show.bs.modal', () => {
        modalElement.style.zIndex = '1060';
    });
    modalElement?.addEventListener('shown.bs.modal', positionToolPopover);
    modalElement?.addEventListener('hidden.bs.modal', () => {
        window.TaskFlowMentions?.hide();
        closeToolPopover();
        if (!document.querySelector('.modal.show')) {
            document.querySelectorAll('.modal-backdrop').forEach(backdropElement => backdropElement.remove());
            document.body.classList.remove('modal-open');
            document.body.style.removeProperty('overflow');
            document.body.style.removeProperty('padding-right');
        }
    });

    window.addEventListener('taskflow:task-moved', async event => {
        try {
            await refreshBoardCard(event.detail.taskId);
        } catch (error) {
            showToast(error.message || 'The moved board card could not be refreshed.');
        }
        try {
            await refreshTaskModal();
        } catch {
            showToast('The move succeeded, but task details could not be refreshed.');
        }
    });
})();
