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

            window.TaskFlowMentions?.hide();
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

    window.TaskFlowMentions?.init(root);

    startTimerTicker();
})();
