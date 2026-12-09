// Progressive enhancement for the Task Details page.
//
// Every POST form on the page (assignments, labels, time, checklist,
// subtasks, comments) keeps its normal server-side behaviour. When
// JavaScript is available we submit it with fetch and swap the refreshed
// page body back in, so the browser never navigates away and the scroll
// position, open panels and running timer survive the update.
(function () {
    'use strict';

    var root = document.getElementById('task-details-root');

    if (!root) {
        return;
    }

    var isBusy = false;
    var timerHandle = null;
    var toastHandle = null;

    function formatDuration(totalSeconds) {
        var hours = Math.floor(totalSeconds / 3600);
        var minutes = Math.floor((totalSeconds % 3600) / 60);
        var seconds = totalSeconds % 60;

        return (hours ? hours + 'h ' : '') + minutes + 'm ' + seconds + 's';
    }

    // A single ticker that follows whichever timer badge is on the page,
    // so replacing the content never leaves an orphaned interval behind.
    function startTimerTicker() {
        if (timerHandle) {
            window.clearInterval(timerHandle);
            timerHandle = null;
        }

        var badge = document.getElementById('timer-elapsed');

        if (!badge || badge.dataset.running !== 'true') {
            return;
        }

        var elapsed = parseInt(badge.dataset.seconds, 10) || 0;

        timerHandle = window.setInterval(function () {
            var current = document.getElementById('timer-elapsed');

            if (!current) {
                window.clearInterval(timerHandle);
                timerHandle = null;
                return;
            }

            elapsed += 1;
            current.textContent = formatDuration(elapsed);
        }, 1000);
    }

    function rememberOpenSections() {
        return Array.prototype.map.call(
            root.querySelectorAll('.collapse.show'),
            function (element) { return element.id; });
    }

    function restoreOpenSections(ids) {
        ids.forEach(function (id) {
            var element = document.getElementById(id);

            if (!element || element.classList.contains('show')) {
                return;
            }

            if (window.bootstrap && window.bootstrap.Collapse) {
                window.bootstrap.Collapse
                    .getOrCreateInstance(element, { toggle: false })
                    .show();
            } else {
                element.classList.add('show');
            }
        });
    }

    function showToast(message, kind) {
        if (!message) {
            return;
        }

        var host = document.getElementById('task-details-toast-host');

        if (!host) {
            host = document.createElement('div');
            host.id = 'task-details-toast-host';
            host.className = 'task-details-toast-host';
            document.body.appendChild(host);
        }

        host.innerHTML = '';

        var toast = document.createElement('div');
        toast.className = 'alert alert-' + (kind || 'success') +
            ' shadow-sm mb-0 task-details-toast';
        toast.setAttribute('role', 'status');
        toast.textContent = message;
        host.appendChild(toast);

        window.requestAnimationFrame(function () {
            toast.classList.add('show');
        });

        if (toastHandle) {
            window.clearTimeout(toastHandle);
        }

        toastHandle = window.setTimeout(function () {
            toast.classList.remove('show');

            window.setTimeout(function () {
                if (toast.parentNode) {
                    toast.parentNode.removeChild(toast);
                }
            }, 250);
        }, 2600);
    }

    function messageFrom(doc, selector) {
        var element = doc.querySelector('#task-details-root ' + selector);

        return element ? element.textContent.trim() : '';
    }

    // ---------------------------------------------------------------
    // @mention suggestions for the comment boxes.
    // ---------------------------------------------------------------

    var mentionMenu = null;
    var mentionItems = [];
    var mentionActiveIndex = -1;
    var mentionTextarea = null;
    var mentionTokenStart = -1;

    function readMentionCandidates() {
        var source = document.getElementById('mention-candidates');

        if (!source) {
            return [];
        }

        try {
            return JSON.parse(source.textContent) || [];
        } catch (exception) {
            return [];
        }
    }

    function hideMentionMenu() {
        if (mentionMenu && mentionMenu.parentNode) {
            mentionMenu.parentNode.removeChild(mentionMenu);
        }

        mentionMenu = null;
        mentionItems = [];
        mentionActiveIndex = -1;
        mentionTextarea = null;
        mentionTokenStart = -1;
    }

    function positionMentionMenu(textarea) {
        if (!mentionMenu) {
            return;
        }

        var field = textarea.getBoundingClientRect();
        var menu = mentionMenu.getBoundingClientRect();
        var top = field.bottom + 4;

        if (top + menu.height > window.innerHeight - 8) {
            top = field.top - menu.height - 4;
        }

        if (top < 8) {
            top = 8;
        }

        mentionMenu.style.left = field.left + 'px';
        mentionMenu.style.top = top + 'px';
        mentionMenu.style.width = field.width + 'px';
    }

    function setMentionActive(index) {
        if (!mentionMenu) {
            return;
        }

        var options = mentionMenu.querySelectorAll('.mention-suggestion');

        if (options.length === 0) {
            return;
        }

        if (index < 0) {
            index = options.length - 1;
        } else if (index >= options.length) {
            index = 0;
        }

        mentionActiveIndex = index;

        Array.prototype.forEach.call(options, function (option, position) {
            var active = position === index;
            option.classList.toggle('active', active);
            option.setAttribute('aria-selected', active ? 'true' : 'false');
        });

        options[index].scrollIntoView({ block: 'nearest' });
    }

    function selectMention(index) {
        var textarea = mentionTextarea;
        var candidate = mentionItems[index];

        if (!textarea || !candidate) {
            return;
        }

        var caret = textarea.selectionStart;
        var before = textarea.value.slice(0, mentionTokenStart);
        var after = textarea.value.slice(caret);
        var inserted = '@' + candidate.email + ' ';
        var nextCaret = before.length + inserted.length;

        textarea.value = before + inserted + after;
        textarea.setSelectionRange(nextCaret, nextCaret);
        textarea.focus();
        hideMentionMenu();
    }

    function createMentionMenu() {
        if (mentionMenu) {
            return mentionMenu;
        }

        mentionMenu = document.createElement('div');
        mentionMenu.id = 'mention-suggestions';
        mentionMenu.className = 'mention-suggestions';
        mentionMenu.setAttribute('role', 'listbox');

        mentionMenu.addEventListener('pointerdown', function (event) {
            var option = event.target.closest('.mention-suggestion');

            if (!option) {
                return;
            }

            event.preventDefault();
            selectMention(parseInt(option.dataset.index, 10));
        });

        document.body.appendChild(mentionMenu);
        return mentionMenu;
    }

    function renderMentionMenu(textarea, tokenStart, query) {
        var needle = query.toLowerCase();
        var matches = readMentionCandidates().filter(function (candidate) {
            if (!needle) {
                return true;
            }

            var name = (candidate.name || '').toLowerCase();
            var email = (candidate.email || '').toLowerCase();

            return name.indexOf(needle) >= 0 || email.indexOf(needle) >= 0;
        }).slice(0, 8);

        if (matches.length === 0) {
            hideMentionMenu();
            return;
        }

        mentionTextarea = textarea;
        mentionTokenStart = tokenStart;
        mentionItems = matches;
        mentionActiveIndex = 0;

        var menu = createMentionMenu();
        menu.innerHTML = '';

        matches.forEach(function (candidate, index) {
            var option = document.createElement('button');
            option.type = 'button';
            option.className = 'mention-suggestion' +
                (index === 0 ? ' active' : '');
            option.setAttribute('role', 'option');
            option.setAttribute(
                'aria-selected',
                index === 0 ? 'true' : 'false');
            option.dataset.index = String(index);

            var name = document.createElement('span');
            name.className = 'mention-name';
            name.textContent = candidate.name;

            var email = document.createElement('span');
            email.className = 'mention-email';
            email.textContent = candidate.email;

            option.appendChild(name);
            option.appendChild(email);
            menu.appendChild(option);
        });

        positionMentionMenu(textarea);
    }

    function handleMentionInput(event) {
        var textarea = event.target;

        if (!textarea.matches ||
            !textarea.matches('textarea[data-mention-input]')) {
            return;
        }

        var caret = textarea.selectionStart;

        if (caret !== textarea.selectionEnd) {
            hideMentionMenu();
            return;
        }

        var before = textarea.value.slice(0, caret);
        var match = before.match(/(?:^|\s)@([A-Za-z0-9._%+\-]*)$/);

        if (!match) {
            hideMentionMenu();
            return;
        }

        var query = match[1];
        renderMentionMenu(textarea, caret - query.length - 1, query);
    }

    function handleMentionKeydown(event) {
        if (!mentionMenu || mentionTextarea !== event.target ||
            event.isComposing) {
            return;
        }

        if (event.key === 'ArrowDown') {
            event.preventDefault();
            setMentionActive(mentionActiveIndex + 1);
        } else if (event.key === 'ArrowUp') {
            event.preventDefault();
            setMentionActive(mentionActiveIndex - 1);
        } else if ((event.key === 'Enter' || event.key === 'Tab') &&
                   !event.shiftKey) {
            event.preventDefault();
            selectMention(mentionActiveIndex);
        } else if (event.key === 'Escape') {
            event.preventDefault();
            hideMentionMenu();
        }
    }

    async function refreshFrom(form) {
        var scrollY = window.scrollY;
        var openSections = rememberOpenSections();
        var buttons = form.querySelectorAll(
            'button[type="submit"], input[type="submit"]');

        isBusy = true;
        root.setAttribute('aria-busy', 'true');
        form.classList.add('is-submitting');

        Array.prototype.forEach.call(buttons, function (button) {
            button.disabled = true;
        });

        try {
            var response = await fetch(form.action, {
                method: 'POST',
                body: new FormData(form),
                credentials: 'same-origin',
                headers: { 'X-Requested-With': 'XMLHttpRequest' }
            });

            var finalUrl = new URL(response.url, window.location.href);

            if (finalUrl.pathname.toLowerCase().indexOf('/account/login') >= 0) {
                window.location.href = finalUrl.href;
                return;
            }

            if (!response.ok) {
                throw new Error('Request failed with status ' + response.status);
            }

            var html = await response.text();
            var doc = new DOMParser().parseFromString(html, 'text/html');
            var fresh = doc.getElementById('task-details-root');

            if (!fresh) {
                // The server answered with something unexpected (for example
                // a full error page). Fall back to a normal navigation.
                window.location.reload();
                return;
            }

            var success = messageFrom(doc, '.alert-success');
            var error = messageFrom(doc, '.alert-danger');

            hideMentionMenu();
            root.innerHTML = fresh.innerHTML;
            restoreOpenSections(openSections);
            startTimerTicker();
            window.scrollTo(0, scrollY);

            if (error) {
                showToast(error, 'danger');
            } else if (success) {
                showToast(success, 'success');
            }
        } catch (exception) {
            showToast(
                'Could not save your change. Please try again.',
                'danger');
        } finally {
            isBusy = false;
            root.removeAttribute('aria-busy');
            form.classList.remove('is-submitting');

            Array.prototype.forEach.call(buttons, function (button) {
                button.disabled = false;
            });
        }
    }

    // Bubble phase on purpose: inline handlers such as
    // onsubmit="return confirm(...)" run first, and a cancelled confirm
    // marks the event as default-prevented so we skip the fetch.
    document.addEventListener('submit', function (event) {
        var form = event.target;

        if (!(form instanceof HTMLFormElement) ||
            !root.contains(form) ||
            event.defaultPrevented ||
            form.hasAttribute('data-ajax-skip') ||
            (form.getAttribute('method') || 'get').toLowerCase() !== 'post') {
            return;
        }

        event.preventDefault();

        if (isBusy) {
            return;
        }

        refreshFrom(form);
    });

    root.addEventListener('input', handleMentionInput);
    root.addEventListener('keydown', handleMentionKeydown);
    root.addEventListener('focusout', function (event) {
        if (event.target.matches &&
            event.target.matches('textarea[data-mention-input]')) {
            hideMentionMenu();
        }
    });

    // Non-capture: the viewport scrolling hides the menu, while the menu's
    // own scrollbar (used by keyboard navigation) does not.
    window.addEventListener('scroll', hideMentionMenu);
    window.addEventListener('resize', hideMentionMenu);

    startTimerTicker();
})();
