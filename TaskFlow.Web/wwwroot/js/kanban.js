// Drag and drop for the Kanban board. Every move is sent to the server,
// which checks permissions and the WIP limit and stores the new order.
// If the server refuses, the card goes back where it was.
(function () {
    'use strict';

    var board = document.getElementById('kanban-board');

    if (!board ||
        typeof dragula === 'undefined' ||
        board.dataset.canMove !== 'true') {
        return;
    }

    var moveUrl = board.dataset.moveUrl;
    var tokenInput = document.querySelector(
        'input[name="__RequestVerificationToken"]');
    var messageBox = document.getElementById('kanban-message');
    var busy = false;
    var origin = null;

    function cardsOf(zone) {
        return Array.prototype.filter.call(zone.children, function (child) {
            return child.classList.contains('kanban-card');
        });
    }

    function showError(text) {
        if (!messageBox) {
            return;
        }

        messageBox.textContent = text;
        messageBox.classList.remove('d-none');
    }

    function clearError() {
        if (messageBox) {
            messageBox.classList.add('d-none');
            messageBox.textContent = '';
        }
    }

    function updateCounts() {
        Array.prototype.forEach.call(
            board.querySelectorAll('.kanban-dropzone'),
            function (zone) {
                var body = zone.closest('.card-body');
                var counter = body ? body.querySelector('.kanban-count') : null;

                if (!counter) {
                    return;
                }

                var text = cardsOf(zone).length + ' task(s)';

                if (zone.dataset.wipLimit) {
                    text += ' / WIP limit ' + zone.dataset.wipLimit;
                }

                counter.textContent = text;
            });
    }

    function revert(card, from) {
        if (from.next && from.next.parentNode === from.parent) {
            from.parent.insertBefore(card, from.next);
        } else {
            from.parent.appendChild(card);
        }
    }

    var drake = dragula(
        Array.prototype.slice.call(
            board.querySelectorAll('.kanban-dropzone')),
        {
            moves: function (card, source, handle) {
                // No dragging while a move is being saved, and never from
                // links, buttons or form controls inside the card.
                return !busy &&
                    card.classList.contains('kanban-card') &&
                    !handle.closest('a, button, input, select, textarea, label, summary');
            },
            accepts: function (card, target) {
                return target.classList.contains('kanban-dropzone');
            }
        });

    drake.on('drag', function (card, source) {
        origin = { parent: source, next: card.nextElementSibling };
        card.classList.add('kanban-dragging');
        clearError();
    });

    drake.on('dragend', function (card) {
        card.classList.remove('kanban-dragging');
    });

    drake.on('drop', function (card, target) {
        var from = origin;

        if (!from) {
            return;
        }

        // Dropped back exactly where it started.
        if (target === from.parent &&
            card.nextElementSibling === from.next) {
            return;
        }

        if (!tokenInput) {
            revert(card, from);
            showError('Security token is missing. Please reload the page.');
            return;
        }

        var index = cardsOf(target).indexOf(card);

        busy = true;
        updateCounts();

        fetch(moveUrl, {
            method: 'POST',
            credentials: 'same-origin',
            headers: {
                'Content-Type': 'application/json',
                'RequestVerificationToken': tokenInput.value
            },
            body: JSON.stringify({
                taskId: card.dataset.taskId,
                targetColumnId: target.dataset.columnId,
                targetIndex: index
            })
        })
            .then(function (response) {
                return response.json()
                    .catch(function () { return {}; })
                    .then(function (data) {
                        return { ok: response.ok, data: data };
                    });
            })
            .then(function (result) {
                if (!result.ok) {
                    throw new Error(
                        result.data.error || 'The task could not be moved.');
                }
            })
            .catch(function (error) {
                revert(card, from);
                showError(error.message || 'The task could not be moved.');
            })
            .finally(function () {
                busy = false;
                updateCounts();
            });
    });
})();