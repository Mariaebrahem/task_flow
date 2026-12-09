(() => {
    const board = document.querySelector('#kanban-board[data-can-move="true"]');
    const token = document.querySelector('#kanban-token input');
    if (!board || !token || !window.bindCardMovement) return;

    const status = document.getElementById('kanban-status');
    const message = document.getElementById('kanban-message');
    const dialog = document.getElementById('kanban-move-dialog');
    const columnPicker = document.getElementById('kanban-move-column');
    const positionPicker = document.getElementById('kanban-move-position');
    const lanes = Array.from(board.querySelectorAll('.board-lane'));
    let selectedCard = null;

    const stackOf = lane => lane.querySelector('.stack');
    const cardsIn = lane => Array.from(stackOf(lane).querySelectorAll('.kanban-card'));
    const availablePositions = (lane, card) => cardsIn(lane).filter(item => item !== card);
    const isSaving = () => board.hasAttribute('aria-busy');

    function showError(text) {
        message.textContent = text;
        message.hidden = false;
        message.scrollIntoView({ block: 'nearest' });
    }

    async function move(card, lane, before) {
        if (isSaving()) return false;
        const source = card.closest('.board-lane');
        const cards = availablePositions(lane, card);
        const targetIndex = before ? cards.indexOf(before) : cards.length;
        if (source === lane && cardsIn(source).indexOf(card) === targetIndex) return false;

        board.setAttribute('aria-busy', 'true');
        message.hidden = true;
        status.textContent = 'Saving task move.';
        try {
            const response = await fetch(board.dataset.moveUrl, {
                method: 'POST',
                credentials: 'same-origin',
                headers: {
                    'Content-Type': 'application/json',
                    'RequestVerificationToken': token.value
                },
                body: JSON.stringify({
                    taskId: card.dataset.taskId,
                    targetColumnId: lane.dataset.boardColumn,
                    targetIndex
                })
            });
            const result = await response.json().catch(() => ({}));
            if (!response.ok || result.success !== true) {
                console.error('Board move request failed:', result.error || response.statusText || response.status);
                showError(result.error || 'The task could not be moved. Reload the board and try again.');
                return false;
            }

            stackOf(lane).insertBefore(card, before);
            if (source !== lane) {
                card.querySelector('[data-task-completed]').hidden = lane.dataset.completed !== 'true';
            }
            for (const changedLane of new Set([source, lane])) {
                const count = cardsIn(changedLane).length;
                changedLane.querySelector('[data-task-count]').textContent = count;
                changedLane.querySelector('[data-task-unit]').textContent = count === 1 ? 'task' : 'tasks';
            }
            return true;
        } catch (error) {
            console.error('Moving a board card failed:', error);
            showError('The move could not be confirmed. Reload the board to check the task’s position.');
            return false;
        } finally {
            if (status.textContent === 'Saving task move.') status.textContent = '';
            board.removeAttribute('aria-busy');
        }
    }

    function openMoveDialog(button) {
        if (isSaving()) return;
        selectedCard = button?.matches('.kanban-card') ? button : button?.closest('.kanban-card');
        if (!selectedCard) return;
        dialog.querySelector('[data-move-title]').textContent = selectedCard.dataset.archiveTitle;
        columnPicker.value = selectedCard.closest('.board-lane').dataset.boardColumn;
        updatePositions();
        dialog.showModal();
    }

    window.openKanbanMoveDialog = openMoveDialog;
    window.moveKanbanCardToColumn = async (card, columnId) => {
        const lane = lanes.find(item => item.dataset.boardColumn === columnId);
        if (!lane || !card) return false;
        return move(card, lane, null);
    };

    function updatePositions() {
        const lane = lanes[columnPicker.selectedIndex];
        const positions = availablePositions(lane, selectedCard);
        positionPicker.replaceChildren(...Array.from({ length: positions.length + 1 }, (_, index) =>
            new Option(index === positions.length ? 'End of column' : 'Before ' + positions[index].dataset.archiveTitle, index)));
        const currentPosition = cardsIn(lane).indexOf(selectedCard);
        positionPicker.selectedIndex = currentPosition < 0 ? positions.length : currentPosition;
    }

    for (const lane of lanes) {
        columnPicker.add(new Option(lane.dataset.columnName, lane.dataset.boardColumn));
    }
    for (const button of board.querySelectorAll('[data-move-task]')) {
        button.hidden = false;
    }

    board.addEventListener('click', event => {
        const button = event.target.closest('[data-move-task]');
        if (!button || isSaving()) return;
        openMoveDialog(button);
    });
    columnPicker.addEventListener('change', updatePositions);
    dialog.querySelector('form').addEventListener('submit', async event => {
        if (event.submitter?.value !== 'move') return;
        event.preventDefault();
        const card = selectedCard;
        const lane = lanes[columnPicker.selectedIndex];
        const before = availablePositions(lane, card)[positionPicker.selectedIndex] || null;
        dialog.close();
        if (await move(card, lane, before)) {
            status.textContent = card.dataset.archiveTitle + ' moved to ' + lane.dataset.columnName + '.';
            window.dispatchEvent(new CustomEvent('taskflow:task-moved', { detail: { taskId: card.dataset.taskId } }));
            card.querySelector('[data-move-task]')?.focus();
        }
    });

    window.bindCardMovement(board, { deck: board, notice: status, move, keyboardMovement: false });
    board.classList.add('kanban-ready');
})();
