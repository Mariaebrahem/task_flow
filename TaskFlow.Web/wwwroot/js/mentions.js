// Shared @mention autocomplete for comment boxes.
//
// The markup provides a JSON payload with the mentionable users:
//   <script type="application/json" id="mention-candidates">[...]</script>
// and every comment textarea that should support mentions carries
// data-mention-input. Call TaskFlowMentions.init(container) once per
// container; the handlers are delegated, so they keep working when the
// container's content is replaced by an in-place refresh.
(function () {
    'use strict';

    var menu = null;
    var items = [];
    var activeIndex = -1;
    var textarea = null;
    var tokenStart = -1;
    var globalListenersBound = false;

    function readCandidates(root) {
        var source = root && root.querySelector('#mention-candidates');

        if (!source) {
            source = document.getElementById('mention-candidates');
        }

        if (!source) {
            return [];
        }

        try {
            return JSON.parse(source.textContent) || [];
        } catch (exception) {
            return [];
        }
    }

    function hide() {
        if (menu && menu.parentNode) {
            menu.parentNode.removeChild(menu);
        }

        menu = null;
        items = [];
        activeIndex = -1;
        textarea = null;
        tokenStart = -1;
    }

    function positionMenu(field) {
        if (!menu) {
            return;
        }

        var rect = field.getBoundingClientRect();
        var menuRect = menu.getBoundingClientRect();
        var top = rect.bottom + 4;

        if (top + menuRect.height > window.innerHeight - 8) {
            top = rect.top - menuRect.height - 4;
        }

        if (top < 8) {
            top = 8;
        }

        menu.style.left = rect.left + 'px';
        menu.style.top = top + 'px';
        menu.style.width = rect.width + 'px';
    }

    function setActive(index) {
        if (!menu) {
            return;
        }

        var options = menu.querySelectorAll('.mention-suggestion');

        if (options.length === 0) {
            return;
        }

        if (index < 0) {
            index = options.length - 1;
        } else if (index >= options.length) {
            index = 0;
        }

        activeIndex = index;

        Array.prototype.forEach.call(options, function (option, position) {
            var active = position === index;
            option.classList.toggle('active', active);
            option.setAttribute('aria-selected', active ? 'true' : 'false');
        });

        options[index].scrollIntoView({ block: 'nearest' });
    }

    function select(index) {
        var field = textarea;
        var candidate = items[index];

        if (!field || !candidate) {
            return;
        }

        var caret = field.selectionStart;
        var before = field.value.slice(0, tokenStart);
        var after = field.value.slice(caret);
        var inserted = '@' + candidate.email + ' ';
        var nextCaret = before.length + inserted.length;

        field.value = before + inserted + after;
        field.setSelectionRange(nextCaret, nextCaret);
        field.focus();
        hide();
    }

    function createMenu() {
        if (menu) {
            return menu;
        }

        menu = document.createElement('div');
        menu.id = 'mention-suggestions';
        menu.className = 'mention-suggestions';
        menu.setAttribute('role', 'listbox');

        menu.addEventListener('pointerdown', function (event) {
            var option = event.target.closest('.mention-suggestion');

            if (!option) {
                return;
            }

            event.preventDefault();
            select(parseInt(option.dataset.index, 10));
        });

        document.body.appendChild(menu);
        return menu;
    }

    function render(root, field, start, query) {
        var needle = query.toLowerCase();
        var matches = readCandidates(root).filter(function (candidate) {
            if (!needle) {
                return true;
            }

            var name = (candidate.name || '').toLowerCase();
            var email = (candidate.email || '').toLowerCase();

            return name.indexOf(needle) >= 0 || email.indexOf(needle) >= 0;
        }).slice(0, 8);

        if (matches.length === 0) {
            hide();
            return;
        }

        textarea = field;
        tokenStart = start;
        items = matches;
        activeIndex = 0;

        var element = createMenu();
        element.innerHTML = '';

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
            element.appendChild(option);
        });

        positionMenu(field);
    }

    function handleInput(event, root) {
        var field = event.target;

        if (!field.matches ||
            !field.matches('textarea[data-mention-input]')) {
            return;
        }

        var caret = field.selectionStart;

        if (caret !== field.selectionEnd) {
            hide();
            return;
        }

        var before = field.value.slice(0, caret);
        var match = before.match(/(?:^|\s)@([A-Za-z0-9._%+\-]*)$/);

        if (!match) {
            hide();
            return;
        }

        var query = match[1];
        render(root, field, caret - query.length - 1, query);
    }

    function handleKeydown(event) {
        if (!menu || textarea !== event.target || event.isComposing) {
            return;
        }

        if (event.key === 'ArrowDown') {
            event.preventDefault();
            setActive(activeIndex + 1);
        } else if (event.key === 'ArrowUp') {
            event.preventDefault();
            setActive(activeIndex - 1);
        } else if ((event.key === 'Enter' || event.key === 'Tab') &&
                   !event.shiftKey) {
            event.preventDefault();
            select(activeIndex);
        } else if (event.key === 'Escape') {
            event.preventDefault();
            hide();
        }
    }

    function init(root) {
        if (!root || root.dataset.taskflowMentions === '1') {
            return;
        }

        root.dataset.taskflowMentions = '1';

        root.addEventListener('input', function (event) {
            handleInput(event, root);
        });
        root.addEventListener('keydown', handleKeydown);
        root.addEventListener('focusout', function (event) {
            if (event.target.matches &&
                event.target.matches('textarea[data-mention-input]')) {
                hide();
            }
        });
        root.addEventListener('submit', hide, true);

        if (!globalListenersBound) {
            globalListenersBound = true;

            // Non-capture: the viewport scrolling hides the menu, while the
            // menu's own scrollbar (used by keyboard navigation) does not.
            window.addEventListener('scroll', hide);
            window.addEventListener('resize', hide);
        }
    }

    window.TaskFlowMentions = {
        init: init,
        hide: hide
    };
})();
