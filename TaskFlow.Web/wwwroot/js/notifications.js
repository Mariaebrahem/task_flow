(function () {
    'use strict';

    var bell = document.getElementById('notification-bell');
    var badge = document.getElementById('notification-badge');

    if (!bell || !window.signalR) {
        return;
    }

    function readCount() {
        if (!badge || badge.classList.contains('d-none')) {
            return 0;
        }

        var value = parseInt(badge.textContent, 10);

        return isNaN(value) ? 0 : value;
    }

    function renderCount(count) {
        if (!badge) {
            return;
        }

        bell.setAttribute('aria-label', count > 0 ? 'Notifications, ' + count + ' unread' : 'Notifications');

        if (count > 0) {
            badge.textContent = count > 99 ? '99+' : String(count);
            badge.classList.remove('d-none');
        } else {
            badge.textContent = '0';
            badge.classList.add('d-none');
        }
    }

    function showToast(notification) {
        var container = document.getElementById('notification-toast-container');

        if (!container) {
            container = document.createElement('div');
            container.id = 'notification-toast-container';
            container.className = 'toast-container position-fixed bottom-0 end-0 p-3';
            document.body.appendChild(container);
        }

        var toastElement = document.createElement('div');
        toastElement.className = 'toast';
        toastElement.setAttribute('role', 'alert');
        toastElement.setAttribute('aria-live', 'assertive');
        toastElement.setAttribute('aria-atomic', 'true');

        var body = document.createElement('div');
        body.className = 'toast-body';

        // textContent everywhere: the title and message are user data and
        // must never be parsed as HTML.
        var title = document.createElement('div');
        title.className = 'fw-semibold mb-1';
        title.textContent = notification.title || 'New notification';
        body.appendChild(title);

        var message = document.createElement('div');
        message.className = 'small';
        message.textContent = notification.message || '';
        body.appendChild(message);

        var footer = document.createElement('div');
        footer.className = 'mt-2 d-flex gap-2';

        if (notification.actionUrl) {
            var open = document.createElement('a');
            open.href = notification.actionUrl;
            open.className = 'btn btn-sm btn-primary';
            open.textContent = 'Open';
            footer.appendChild(open);
        }

        var dismiss = document.createElement('button');
        dismiss.type = 'button';
        dismiss.className = 'btn btn-sm btn-outline-secondary';
        dismiss.setAttribute('data-bs-dismiss', 'toast');
        dismiss.textContent = 'Dismiss';
        footer.appendChild(dismiss);

        body.appendChild(footer);
        toastElement.appendChild(body);
        container.appendChild(toastElement);

        var toast = new bootstrap.Toast(toastElement, { delay: 8000 });
        toast.show();

        toastElement.addEventListener('hidden.bs.toast', function () {
            toastElement.remove();
        });
    }

    var connection = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/notifications')
        .withAutomaticReconnect()
        .build();

    connection.on('ReceiveNotification', function (notification) {
        // The notifications page is server-rendered, so reload it to show
        // the new row without a manual refresh.
        if (window.location.pathname.toLowerCase().indexOf('/notification') === 0) {
            window.location.reload();
            return;
        }

        renderCount(readCount() + 1);
        showToast(notification);
    });

    connection.start().catch(function (error) {
        // A failed connection only costs live updates; the bell still
        // shows the correct server-rendered count on the next page load.
        console.error('notification hub connection failed', error);
    });
})();
