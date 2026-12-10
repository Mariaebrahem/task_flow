(() => {
    'use strict';

    const page = document.querySelector('.notes-page');
    if (!page) return;

    const board = document.getElementById('notes-board');
    const modalEl = document.getElementById('note-editor');
    const form = document.getElementById('note-editor-form');
    if (!board || !modalEl || !form) return;

    const modal = bootstrap.Modal.getOrCreateInstance(modalEl);
    const feedback = document.getElementById('notes-feedback');
    const searchInput = document.getElementById('notes-search');
    const searchClear = document.getElementById('notes-search-clear');
    const categorySelect = document.getElementById('notes-category');
    const tabs = Array.from(document.querySelectorAll('[data-notes-tab]'));

    const idInput = document.getElementById('note-id');
    const titleInput = document.getElementById('note-title');
    const contentInput = document.getElementById('note-content');
    const categoryInput = document.getElementById('note-category');
    const pinnedInput = document.getElementById('note-pinned');
    const statusEl = document.getElementById('note-editor-status');
    const saveButton = document.getElementById('note-save');
    const deleteButton = document.getElementById('note-delete');
    const archiveButton = document.getElementById('note-archive');
    const archiveLabel = document.getElementById('note-archive-label');
    const editorTitle = document.getElementById('note-editor-title');
    const colorButtons = Array.from(document.querySelectorAll('[data-note-color]'));

    const tokenInput = document.querySelector('#notes-antiforgery input[name="__RequestVerificationToken"]');
    const token = tokenInput ? tokenInput.value : '';

    const state = {
        id: null,
        color: '',
        pinned: false,
        archived: false,
        snapshot: '',
        dirty: false,
        saving: false,
        allowClose: false,
        trigger: null
    };

    let boardRequest = 0;
    let searchTimer = null;

    // ---------------------------------------------------------
    // Feedback and HTTP helpers
    // ---------------------------------------------------------

    function showFeedback(message, type) {
        if (!feedback) return;

        feedback.textContent = message;
        feedback.className = 'note-feedback note-feedback-' + (type || 'success');
        feedback.hidden = false;

        window.clearTimeout(showFeedback.timer);
        showFeedback.timer = window.setTimeout(() => {
            feedback.hidden = true;
        }, 4200);
    }

    function bodyFrom(data) {
        const body = new URLSearchParams();

        Object.entries(data).forEach(([key, value]) => {
            body.append(key, value === null || value === undefined ? '' : String(value));
        });

        return body;
    }

    async function post(url, data) {
        const response = await fetch(url, {
            method: 'POST',
            headers: {
                'Content-Type': 'application/x-www-form-urlencoded; charset=UTF-8',
                'RequestVerificationToken': token,
                'X-Requested-With': 'XMLHttpRequest'
            },
            body: bodyFrom(data)
        });

        const contentType = response.headers.get('content-type') || '';
        const payload = contentType.includes('application/json')
            ? await response.json().catch(() => null)
            : null;

        if (!response.ok) {
            const message = payload && payload.message
                ? payload.message
                : response.status === 404
                    ? 'That note was not found.'
                    : response.status === 400
                        ? 'Please check the note and try again.'
                        : 'Something went wrong. Please try again.';
            throw new Error(message);
        }

        return payload;
    }

    async function fetchNote(id) {
        const response = await fetch(
            page.dataset.getUrl + '?id=' + encodeURIComponent(id),
            { headers: { 'X-Requested-With': 'XMLHttpRequest' } });

        if (response.status === 404) {
            throw new Error('That note was not found.');
        }

        if (!response.ok) {
            throw new Error('The note could not be loaded.');
        }

        return response.json();
    }

    // ---------------------------------------------------------
    // Board refresh, counts, categories
    // ---------------------------------------------------------

    function currentFilters() {
        return {
            search: searchInput ? searchInput.value.trim() : '',
            category: categorySelect ? categorySelect.value : '',
            archived: board.dataset.archived === 'true'
        };
    }

    function syncCounts() {
        const counts = board.querySelector('.notes-counts');
        if (!counts) return;

        const active = counts.dataset.activeCount || '0';
        const archivedCount = counts.dataset.archivedCount || '0';

        document.querySelectorAll('[data-count-active]').forEach(el => {
            el.textContent = active;
        });
        document.querySelectorAll('[data-count-archived]').forEach(el => {
            el.textContent = archivedCount;
        });
    }

    function syncCategories() {
        const dataEl = board.querySelector('#notes-categories-data');
        let categories = [];

        if (dataEl) {
            try {
                const parsed = JSON.parse(dataEl.textContent || '[]');
                categories = Array.isArray(parsed) ? parsed : [];
            } catch {
                categories = [];
            }
        }

        if (categorySelect) {
            const current = categorySelect.value;
            categorySelect.replaceChildren();

            const all = document.createElement('option');
            all.value = '';
            all.textContent = 'All categories';
            categorySelect.appendChild(all);

            categories.forEach(category => {
                const option = document.createElement('option');
                option.value = category;
                option.textContent = category;
                categorySelect.appendChild(option);
            });

            categorySelect.value = categories.includes(current) ? current : '';
        }

        const datalist = document.getElementById('note-category-list');
        if (datalist) {
            datalist.replaceChildren();
            categories.forEach(category => {
                const option = document.createElement('option');
                option.value = category;
                datalist.appendChild(option);
            });
        }
    }

    function updateSearchClear() {
        if (!searchClear || !searchInput) return;
        searchClear.hidden = searchInput.value.length === 0;
    }

    async function loadBoard() {
        const requestId = ++boardRequest;
        const { search, category, archived } = currentFilters();

        board.setAttribute('aria-busy', 'true');
        board.classList.add('is-loading');

        try {
            const params = new URLSearchParams({
                search,
                category,
                archived: archived ? 'true' : 'false'
            });

            const response = await fetch(
                page.dataset.boardUrl + '?' + params.toString(),
                { headers: { 'X-Requested-With': 'XMLHttpRequest' } });

            if (!response.ok) {
                throw new Error('The notes could not be refreshed.');
            }

            const html = await response.text();

            if (requestId !== boardRequest) return;

            board.innerHTML = html;
            syncCounts();
            syncCategories();
            updateSearchClear();
        } catch (error) {
            if (requestId === boardRequest) {
                showFeedback(error.message, 'error');
            }
        } finally {
            if (requestId === boardRequest) {
                board.removeAttribute('aria-busy');
                board.classList.remove('is-loading');
            }
        }
    }

    // ---------------------------------------------------------
    // Editor state
    // ---------------------------------------------------------

    function setStatus(text, kind) {
        if (!statusEl) return;
        statusEl.textContent = text;
        statusEl.dataset.state = kind || 'idle';
    }

    function setColor(color) {
        state.color = color || '';

        colorButtons.forEach(button => {
            const matches = (button.dataset.noteColor || '') === state.color;
            button.setAttribute('aria-pressed', matches ? 'true' : 'false');
        });
    }

    function formSnapshot() {
        return JSON.stringify({
            title: titleInput.value.trim(),
            content: contentInput.value,
            category: categoryInput.value.trim(),
            color: state.color,
            pinned: pinnedInput.checked
        });
    }

    function takeSnapshot() {
        state.snapshot = formSnapshot();
    }

    function syncDirty() {
        if (!modalEl.classList.contains('show') || state.saving) return;

        const dirty = formSnapshot() !== state.snapshot;
        if (dirty === state.dirty) return;

        state.dirty = dirty;
        setStatus(
            dirty ? 'Unsaved changes' : 'All changes saved',
            dirty ? 'dirty' : 'saved');
    }

    function fillEditor(note) {
        state.id = note ? note.id : null;
        state.pinned = note ? Boolean(note.isPinned) : false;
        state.archived = note ? Boolean(note.isArchived) : false;

        idInput.value = state.id || '';
        titleInput.value = note ? note.title || '' : '';
        contentInput.value = note ? note.content || '' : '';
        categoryInput.value = note ? note.category || '' : '';
        pinnedInput.checked = state.pinned;

        setColor(note ? note.color || '' : '');

        editorTitle.textContent = note ? 'Edit note' : 'New note';
        deleteButton.hidden = !note;
        archiveButton.hidden = !note;
        archiveLabel.textContent = state.archived ? 'Restore' : 'Archive';

        state.saving = false;
        saveButton.disabled = false;
        takeSnapshot();
        state.dirty = false;
        state.allowClose = false;
        setStatus(note ? 'All changes saved' : 'Not saved', note ? 'saved' : 'idle');
    }

    async function openEditor(id) {
        try {
            const note = id ? await fetchNote(id) : null;
            fillEditor(note);
            state.trigger = document.activeElement;
            modal.show();
            window.setTimeout(() => titleInput.focus(), 180);
        } catch (error) {
            showFeedback(error.message, 'error');
            await loadBoard();
        }
    }

    // ---------------------------------------------------------
    // Save / delete / archive
    // ---------------------------------------------------------

    async function save(saveAndClose) {
        if (state.saving) return;

        const title = titleInput.value.trim();
        const content = contentInput.value;
        const category = categoryInput.value.trim();

        if (title.length === 0 && content.trim().length === 0) {
            setStatus('Add a title or some content', 'error');
            showFeedback('Add a title or some content before saving.', 'error');
            titleInput.focus();
            return;
        }

        state.saving = true;
        saveButton.disabled = true;
        setStatus('Saving…', 'saving');

        const data = {
            title,
            content,
            category,
            color: state.color,
            pinned: pinnedInput.checked
        };

        if (state.id) {
            data.id = state.id;
        }

        try {
            const payload = await post(page.dataset.saveUrl, data);

            if (payload && payload.id) {
                state.id = payload.id;
                idInput.value = payload.id;
            }

            editorTitle.textContent = 'Edit note';
            deleteButton.hidden = false;
            archiveButton.hidden = false;
            state.pinned = pinnedInput.checked;
            takeSnapshot();
            state.dirty = false;
            setStatus('All changes saved', 'saved');
            showFeedback('Note saved.');

            await loadBoard();

            if (saveAndClose) {
                state.allowClose = true;
                modal.hide();
            }
        } catch (error) {
            setStatus(error.message, 'error');
            showFeedback(error.message, 'error');
        } finally {
            state.saving = false;
            saveButton.disabled = false;
        }
    }

    async function deleteCurrent() {
        if (!state.id) return;

        if (!window.confirm('Delete this note permanently? This cannot be undone.')) {
            return;
        }

        try {
            await post(page.dataset.deleteUrl, { id: state.id });
            state.dirty = false;
            state.allowClose = true;
            modal.hide();
            showFeedback('Note deleted.');
            await loadBoard();
        } catch (error) {
            showFeedback(error.message, 'error');
        }
    }

    async function toggleArchiveCurrent() {
        if (!state.id) return;

        const archived = !state.archived;

        try {
            await post(page.dataset.archiveUrl, { id: state.id, archived });
            state.dirty = false;
            state.allowClose = true;
            modal.hide();
            showFeedback(archived ? 'Note archived.' : 'Note restored.');
            await loadBoard();
        } catch (error) {
            showFeedback(error.message, 'error');
        }
    }

    // ---------------------------------------------------------
    // Events
    // ---------------------------------------------------------

    form.addEventListener('submit', event => {
        event.preventDefault();
        save(false);
    });

    modalEl.addEventListener('keydown', event => {
        if ((event.ctrlKey || event.metaKey) &&
            event.key.toLowerCase() === 's') {
            event.preventDefault();
            save(false);
        }
    });

    modalEl.addEventListener('hide.bs.modal', event => {
        if (state.saving) {
            event.preventDefault();
            return;
        }

        if (!state.allowClose && state.dirty) {
            if (!window.confirm('Discard unsaved changes? Your edits will be lost.')) {
                event.preventDefault();
                return;
            }

            state.dirty = false;
        }

        // Move focus out before the dialog is hidden so assistive technology
        // never sees a focused control inside an aria-hidden container.
        const active = document.activeElement;
        if (active && modalEl.contains(active) && typeof active.blur === 'function') {
            active.blur();
        }
    });

    modalEl.addEventListener('hidden.bs.modal', () => {
        state.allowClose = false;

        const trigger = state.trigger;
        state.trigger = null;

        if (trigger && document.contains(trigger)) {
            trigger.focus();
        }
    });

    window.addEventListener('beforeunload', event => {
        if (!state.dirty) return;
        event.preventDefault();
        event.returnValue = '';
    });

    [titleInput, contentInput, categoryInput].forEach(input => {
        input.addEventListener('input', syncDirty);
    });

    pinnedInput.addEventListener('change', syncDirty);

    colorButtons.forEach(button => {
        button.addEventListener('click', () => {
            setColor(button.dataset.noteColor || '');
            syncDirty();
        });
    });

    deleteButton.addEventListener('click', deleteCurrent);
    archiveButton.addEventListener('click', toggleArchiveCurrent);

    if (searchInput) {
        searchInput.addEventListener('input', () => {
            updateSearchClear();
            window.clearTimeout(searchTimer);
            searchTimer = window.setTimeout(loadBoard, 250);
        });
    }

    if (searchClear) {
        searchClear.addEventListener('click', () => {
            searchInput.value = '';
            updateSearchClear();
            loadBoard();
            searchInput.focus();
        });
    }

    if (categorySelect) {
        categorySelect.addEventListener('change', loadBoard);
    }

    tabs.forEach(tab => {
        tab.addEventListener('click', () => {
            const archived = tab.dataset.notesTab === 'archived';
            board.dataset.archived = archived ? 'true' : 'false';

            tabs.forEach(other => {
                other.setAttribute(
                    'aria-selected',
                    other === tab ? 'true' : 'false');
            });

            loadBoard();
        });
    });

    page.addEventListener('click', event => {
        if (event.target.closest('[data-note-new]')) {
            event.preventDefault();
            openEditor(null);
            return;
        }

        if (event.target.closest('[data-notes-clear-filters]')) {
            event.preventDefault();
            if (searchInput) searchInput.value = '';
            if (categorySelect) categorySelect.value = '';
            updateSearchClear();
            loadBoard();
        }
    });

    board.addEventListener('click', async event => {
        const actionEl = event.target.closest('[data-note-action]');
        if (!actionEl) return;

        const card = actionEl.closest('.note-card');
        if (!card) return;

        const id = card.dataset.noteId;
        const action = actionEl.dataset.noteAction;

        if (action === 'edit') {
            event.preventDefault();
            openEditor(id);
            return;
        }

        event.preventDefault();

        if (action === 'pin') {
            const pinned = actionEl.dataset.pinned === 'true';

            try {
                await post(page.dataset.pinUrl, { id, pinned });
                showFeedback(pinned ? 'Note pinned.' : 'Note unpinned.');
                await loadBoard();
            } catch (error) {
                showFeedback(error.message, 'error');
            }

            return;
        }

        if (action === 'archive') {
            const archived = actionEl.dataset.archived === 'true';

            try {
                await post(page.dataset.archiveUrl, { id, archived });
                showFeedback(archived ? 'Note archived.' : 'Note restored.');
                await loadBoard();
            } catch (error) {
                showFeedback(error.message, 'error');
            }

            return;
        }

        if (action === 'delete') {
            if (!window.confirm('Delete this note permanently? This cannot be undone.')) {
                return;
            }

            try {
                await post(page.dataset.deleteUrl, { id });
                showFeedback('Note deleted.');
                await loadBoard();
            } catch (error) {
                showFeedback(error.message, 'error');
            }
        }
    });

    // Initial state
    updateSearchClear();
    syncCategories();
})();
