const $ = id => document.getElementById(id);

const state = {
    token: localStorage.getItem('library.token'),
    user: null,
    reference: { authors: [], genres: [], publishers: [], employees: [] },
    allBooks: [],
    catalogBooks: [],
    readers: [],
    loans: [],
    cart: { items: [], totalQuantity: 0 },
    orders: [],
    editingBookId: null,
    editingReaderId: null,
    currentView: 'catalog'
};

const roleLabels = { Admin: 'Администратор', Manager: 'Менеджер', Reader: 'Читатель' };
const statusLabels = {
    New: 'Новый',
    Processing: 'В обработке',
    Ready: 'Готов',
    Completed: 'Завершён',
    Cancelled: 'Отменён'
};
const nextStatuses = {
    New: ['Processing', 'Cancelled'],
    Processing: ['Ready', 'Cancelled'],
    Ready: ['Completed', 'Cancelled'],
    Completed: [],
    Cancelled: []
};

function esc(value) {
    return String(value ?? '').replace(/[&<>"']/g, character => ({
        '&': '&amp;',
        '<': '&lt;',
        '>': '&gt;',
        '"': '&quot;',
        "'": '&#39;'
    }[character]));
}

function formatDate(value) {
    return value ? new Date(value).toLocaleDateString('ru-RU') : '—';
}

function formatDateTime(value) {
    return value ? new Date(value).toLocaleString('ru-RU', {
        day: '2-digit',
        month: '2-digit',
        year: 'numeric',
        hour: '2-digit',
        minute: '2-digit'
    }) : '—';
}

function statusLabel(status) {
    return statusLabels[status] || status;
}

function isStaff() {
    return state.user?.role === 'Admin' || state.user?.role === 'Manager';
}

function isAdmin() {
    return state.user?.role === 'Admin';
}

function showError(message) {
    const element = $('error');
    element.textContent = message || 'Произошла ошибка.';
    element.hidden = false;
    $('notice').hidden = true;
}

function showNotice(message) {
    const element = $('notice');
    element.textContent = message;
    element.hidden = false;
    $('error').hidden = true;
    window.clearTimeout(showNotice.timer);
    showNotice.timer = window.setTimeout(() => {
        element.hidden = true;
    }, 5000);
}

function clearMessages() {
    $('error').hidden = true;
    $('notice').hidden = true;
}

async function guard(action) {
    try {
        await action();
    } catch (error) {
        showError(error.message || 'Произошла ошибка.');
    }
}

async function api(path, options = {}) {
    const hasBody = options.body !== undefined;
    const headers = {};

    if (hasBody) {
        headers['Content-Type'] = 'application/json';
    }

    if (state.token) {
        headers.Authorization = `Bearer ${state.token}`;
    }

    let response;

    try {
        response = await fetch(path, {
            method: options.method || 'GET',
            headers,
            body: hasBody ? JSON.stringify(options.body) : undefined
        });
    } catch {
        throw new Error('Нет связи с API. Проверьте, что сервер Library.Api запущен.');
    }

    const text = await response.text();
    let data = null;

    if (text) {
        try {
            data = JSON.parse(text);
        } catch {
            data = text;
        }
    }

    if (!response.ok) {
        if (response.status === 401 && !path.startsWith('/api/auth/')) {
            clearSession();
            setAuthView();
        }

        throw new Error(data?.message || `Ошибка запроса (HTTP ${response.status}).`);
    }

    return data;
}

function fillSelect(id, items, placeholder = '') {
    const select = $(id);
    const previous = select.value;
    select.innerHTML = (placeholder ? `<option value="">${esc(placeholder)}</option>` : '') +
        items.map(item => `<option value="${item.id}">${esc(item.name)}</option>`).join('');

    if (previous && [...select.options].some(option => option.value === previous)) {
        select.value = previous;
    }
}

function setSession(response) {
    state.token = response.token;
    state.user = response.user;
    localStorage.setItem('library.token', response.token);
    localStorage.setItem('library.user', JSON.stringify(response.user));
}

function clearSession() {
    state.token = null;
    state.user = null;
    localStorage.removeItem('library.token');
    localStorage.removeItem('library.user');
}

function setAuthView() {
    $('auth-view').hidden = false;
    $('app-view').hidden = true;
    $('user-panel').hidden = true;
    $('nav').querySelectorAll('button').forEach(button => button.classList.remove('active'));
}

function showSection(name) {
    state.currentView = name;
    document.querySelectorAll('.view').forEach(view => {
        view.hidden = view.id !== `view-${name}`;
    });
    $('nav').querySelectorAll('button[data-view]').forEach(button => {
        button.classList.toggle('active', button.dataset.view === name);
    });
}

async function showView(name) {
    if (!state.user) {
        return;
    }

    if (name === 'books-admin' && !isAdmin()) {
        return;
    }

    if ((name === 'readers' || name === 'loans') && !isStaff()) {
        return;
    }

    showSection(name);
    clearMessages();

    if (name === 'catalog') {
        await loadCatalog();
    } else if (name === 'cart') {
        await loadCart();
    } else if (name === 'orders') {
        await loadOrders();
    } else if (name === 'books-admin') {
        await loadAllBooks();
    } else if (name === 'readers') {
        await loadReaders();
    } else if (name === 'loans') {
        await loadLoans();
    }
}

function applyRoleVisibility(role) {
    const staff = role === 'Admin' || role === 'Manager';
    const admin = role === 'Admin';

    document.querySelectorAll('[data-staff]').forEach(element => {
        element.hidden = !staff;
    });
    document.querySelectorAll('[data-admin]').forEach(element => {
        element.hidden = !admin;
    });

    $('orders-title').textContent = staff ? 'Заказы' : 'Мои заказы';
    $('orders-hint').textContent = staff
        ? 'Администратор и менеджер видят все заказы, меняют статусы и комментарии.'
        : 'Заказы, оформленные из вашей корзины. Отменить можно заказ, который ещё не завершён.';
}

async function loadReference() {
    const data = await api('/api/reference');
    state.reference = data;

    fillSelect('catalog-genre', data.genres, 'Все жанры');
    fillSelect('book-genre', data.genres, 'Жанр');
    fillSelect('book-publisher', data.publishers, 'Издательство');
    fillSelect('book-authors', data.authors);
    fillSelect('loan-employee', data.employees, 'Сотрудник');
}

async function initApp(user) {
    state.user = user;
    $('auth-view').hidden = true;
    $('app-view').hidden = false;
    $('user-panel').hidden = false;
    $('user-name').textContent = user.fullName;
    $('user-role').textContent = roleLabels[user.role] || user.role;

    applyRoleVisibility(user.role);
    showSection('catalog');

    await loadReference();
    await Promise.all([
        loadAllBooks(),
        loadCart(),
        loadOrders(),
        isStaff() ? loadReaders() : Promise.resolve(),
        isStaff() ? loadLoans() : Promise.resolve()
    ]);
    await loadCatalog();
}

async function loadAllBooks() {
    state.allBooks = await api('/api/books');
    renderAdminBooks();
    fillLoanBookSelect();
}

function fillLoanBookSelect() {
    fillSelect(
        'loan-book',
        state.allBooks.map(book => ({
            id: book.id,
            name: `${book.title} (${book.availableCopies}/${book.totalCopies})`
        })),
        'Книга');
}

async function loadCatalog() {
    const params = new URLSearchParams();
    const search = $('catalog-search').value.trim();
    const genreId = $('catalog-genre').value;
    const availability = $('catalog-availability').value;

    if (search) params.set('search', search);
    if (genreId) params.set('genreId', genreId);
    if (availability) params.set('availableOnly', availability);
    params.set('sortBy', $('catalog-sort').value);
    params.set('sortDir', $('catalog-direction').value);

    state.catalogBooks = await api(`/api/books?${params.toString()}`);
    renderCatalog();
}

function renderCatalog() {
    const body = $('catalog-body');

    if (state.catalogBooks.length === 0) {
        body.innerHTML = '<tr><td colspan="7" class="empty">Книги не найдены. Измените условия поиска.</td></tr>';
        return;
    }

    body.innerHTML = state.catalogBooks.map(book => `
        <tr>
            <td>${esc(book.title)}</td>
            <td>${book.authors.map(author => esc(author.name)).join(', ')}</td>
            <td>${esc(book.genreName)}</td>
            <td>${esc(book.publisherName)}</td>
            <td>${book.publishYear ?? '—'}</td>
            <td>${book.availableCopies} / ${book.totalCopies}</td>
            <td>
                <div class="quantity">
                    <input id="catalog-qty-${book.id}"
                           type="number"
                           min="1"
                           max="${book.availableCopies}"
                           value="1"
                           ${book.availableCopies <= 0 ? 'disabled' : ''}>
                    <button type="button"
                            onclick="addToCart(${book.id})"
                            ${book.availableCopies <= 0 ? 'disabled' : ''}>
                        ${book.availableCopies <= 0 ? 'Нет в наличии' : 'В корзину'}
                    </button>
                </div>
            </td>
        </tr>`).join('');
}

async function addToCart(bookId) {
    const quantity = Number($(`catalog-qty-${bookId}`)?.value || 1);

    try {
        state.cart = await api('/api/cart', {
            method: 'POST',
            body: { bookId, quantity }
        });
        renderCart();
        showNotice('Книга добавлена в корзину.');
    } catch (error) {
        showError(error.message);
    }
}

async function loadCart() {
    state.cart = await api('/api/cart');
    renderCart();
}

function renderCart() {
    const body = $('cart-body');
    $('cart-total').textContent = state.cart.items.length
        ? `Экземпляров: ${state.cart.totalQuantity}`
        : 'Корзина пуста';
    $('checkout-button').disabled = state.cart.items.length === 0;

    if (state.cart.items.length === 0) {
        body.innerHTML = '<tr><td colspan="6" class="empty">Корзина пуста. Добавьте книги из каталога.</td></tr>';
        return;
    }

    body.innerHTML = state.cart.items.map(item => `
        <tr>
            <td>${esc(item.title)}</td>
            <td>${item.authors.map(author => esc(author.name)).join(', ')}</td>
            <td>${esc(item.genreName)}</td>
            <td>${item.availableCopies}</td>
            <td>
                <div class="quantity">
                    <input type="number"
                           min="1"
                           max="${item.availableCopies}"
                           value="${item.quantity}"
                           onchange="setCartQuantity(${item.bookId}, this.value)">
                    <button type="button"
                            class="secondary"
                            onclick="setCartQuantity(${item.bookId}, ${item.quantity - 1})"
                            ${item.quantity <= 1 ? 'disabled' : ''}>−</button>
                    <button type="button"
                            class="secondary"
                            onclick="setCartQuantity(${item.bookId}, ${item.quantity + 1})"
                            ${item.quantity >= item.availableCopies ? 'disabled' : ''}>+</button>
                </div>
            </td>
            <td class="actions-cell">
                <button type="button" class="danger" onclick="removeCartItem(${item.bookId})">Удалить</button>
            </td>
        </tr>`).join('');
}

async function setCartQuantity(bookId, value) {
    const quantity = Number(value);

    try {
        state.cart = await api(`/api/cart/${bookId}`, {
            method: 'PUT',
            body: { quantity: Number.isFinite(quantity) ? quantity : 0 }
        });
        renderCart();
    } catch (error) {
        showError(error.message);

        try {
            await loadCart();
        } catch {
            // Ошибка уже показана пользователю; оставляем текущее состояние корзины.
        }
    }
}

async function removeCartItem(bookId) {
    try {
        state.cart = await api(`/api/cart/${bookId}`, { method: 'DELETE' });
        renderCart();
    } catch (error) {
        showError(error.message);
    }
}

async function checkout() {
    if (state.cart.items.length === 0) {
        showError('Корзина пуста.');
        return;
    }

    try {
        const order = await api('/api/orders', {
            method: 'POST',
            body: { comment: $('checkout-comment').value.trim() }
        });

        $('checkout-comment').value = '';
        state.cart = { items: [], totalQuantity: 0 };
        renderCart();
        await Promise.all([loadAllBooks(), loadCatalog()]);
        await showView('orders');
        showNotice(`Заказ №${order.id} оформлен.`);
    } catch (error) {
        showError(error.message);
    }
}

async function loadOrders() {
    state.orders = await api('/api/orders');
    renderOrders();
}

function renderOrders() {
    const container = $('orders-list');
    const staff = isStaff();

    if (state.orders.length === 0) {
        container.innerHTML = `<p class="empty">${staff ? 'Заказов пока нет.' : 'Вы ещё не оформили ни одного заказа.'}</p>`;
        return;
    }

    container.innerHTML = state.orders.map(order => {
        const canCancel = ['New', 'Processing', 'Ready'].includes(order.status);
        const statusOptions = [order.status, ...(nextStatuses[order.status] || [])]
            .map(status => `<option value="${status}">${esc(statusLabel(status))}</option>`)
            .join('');

        const items = order.items
            .map(item => `<li>${esc(item.bookTitle)} — ${item.quantity} шт.</li>`)
            .join('');

        const staffControls = staff ? `
            <div class="order-controls">
                <label>Статус
                    <select id="order-status-${order.id}">${statusOptions}</select>
                </label>
                <label class="comment-label">Комментарий
                    <input id="order-comment-${order.id}" maxlength="500" value="${esc(order.comment ?? '')}">
                </label>
                <button type="button" onclick="updateOrder(${order.id})">Сохранить</button>
            </div>` : '';

        const readerControls = !staff && canCancel ? `
            <div class="order-controls">
                <button type="button" class="danger" onclick="cancelOrder(${order.id})">Отменить заказ</button>
            </div>` : '';

        return `
            <article class="order-card">
                <div class="order-head">
                    <strong>Заказ №${order.id}</strong>
                    <span class="badge status-${order.status.toLowerCase()}">${esc(statusLabel(order.status))}</span>
                </div>
                <div class="order-meta">
                    Клиент: ${esc(order.userFullName)} (${esc(order.userLogin)})
                    ${order.readerName ? ` · Читатель: ${esc(order.readerName)}` : ''}
                    · Оформлен: ${formatDateTime(order.createdAt)}
                </div>
                <ul class="order-items">${items}</ul>
                ${order.comment ? `<p class="order-comment">Комментарий: ${esc(order.comment)}</p>` : ''}
                ${staffControls}
                ${readerControls}
            </article>`;
    }).join('');
}

async function updateOrder(orderId) {
    try {
        await api(`/api/orders/${orderId}`, {
            method: 'PUT',
            body: {
                status: $(`order-status-${orderId}`).value,
                comment: $(`order-comment-${orderId}`).value.trim()
            }
        });

        await Promise.all([loadOrders(), loadAllBooks(), loadCatalog()]);
        showNotice('Заказ обновлён.');
    } catch (error) {
        showError(error.message);
    }
}

async function cancelOrder(orderId) {
    if (!window.confirm(`Отменить заказ №${orderId}?`)) {
        return;
    }

    try {
        await api(`/api/orders/${orderId}/cancel`, { method: 'POST' });
        await Promise.all([loadOrders(), loadAllBooks(), loadCatalog()]);
        showNotice('Заказ отменён.');
    } catch (error) {
        showError(error.message);
    }
}

function renderAdminBooks() {
    const body = $('books-admin-body');

    if (state.allBooks.length === 0) {
        body.innerHTML = '<tr><td colspan="7" class="empty">Книг пока нет.</td></tr>';
        return;
    }

    body.innerHTML = state.allBooks.map(book => `
        <tr>
            <td>${esc(book.title)}</td>
            <td>${book.authors.map(author => esc(author.name)).join(', ')}</td>
            <td>${esc(book.genreName)}</td>
            <td>${esc(book.publisherName)}</td>
            <td>${book.publishYear ?? '—'}</td>
            <td>${book.availableCopies} / ${book.totalCopies}</td>
            <td class="actions-cell">
                <button type="button" onclick="editBook(${book.id})">Изменить</button>
                <button type="button" class="danger" onclick="deleteBook(${book.id})">Удалить</button>
            </td>
        </tr>`).join('');
}

function editBook(bookId) {
    const book = state.allBooks.find(item => item.id === bookId);
    if (!book) {
        return;
    }

    state.editingBookId = bookId;
    $('book-title').value = book.title;
    $('book-genre').value = book.genreId;
    $('book-publisher').value = book.publisherId;
    $('book-year').value = book.publishYear ?? '';
    $('book-copies').value = book.totalCopies;

    const selected = new Set(book.authors.map(author => author.id));
    [...$('book-authors').options].forEach(option => {
        option.selected = selected.has(Number(option.value));
    });

    $('book-save').textContent = 'Сохранить изменения';
    $('book-title').focus();
}

function resetBookForm() {
    state.editingBookId = null;
    $('book-form').reset();
    $('book-copies').value = '1';
    [...$('book-authors').options].forEach(option => {
        option.selected = false;
    });
    $('book-save').textContent = 'Добавить книгу';
}

async function saveBook(event) {
    event.preventDefault();

    const payload = {
        title: $('book-title').value.trim(),
        authorIds: [...$('book-authors').selectedOptions].map(option => Number(option.value)),
        genreId: Number($('book-genre').value),
        publisherId: Number($('book-publisher').value),
        publishYear: $('book-year').value ? Number($('book-year').value) : null,
        totalCopies: Number($('book-copies').value)
    };

    try {
        if (state.editingBookId) {
            await api(`/api/books/${state.editingBookId}`, { method: 'PUT', body: payload });
            showNotice('Книга изменена.');
        } else {
            await api('/api/books', { method: 'POST', body: payload });
            showNotice('Книга добавлена.');
        }

        resetBookForm();
        await Promise.all([loadAllBooks(), loadCatalog()]);
    } catch (error) {
        showError(error.message);
    }
}

async function deleteBook(bookId) {
    if (!window.confirm('Удалить книгу?')) {
        return;
    }

    try {
        await api(`/api/books/${bookId}`, { method: 'DELETE' });
        await Promise.all([loadAllBooks(), loadCatalog()]);
        showNotice('Книга удалена.');
    } catch (error) {
        showError(error.message);
    }
}

async function loadReaders() {
    state.readers = await api('/api/readers');
    fillSelect(
        'loan-reader',
        state.readers.map(reader => ({ id: reader.id, name: reader.fullName })),
        'Читатель');
    renderReaders();
}

function renderReaders() {
    const body = $('readers-body');

    if (state.readers.length === 0) {
        body.innerHTML = '<tr><td colspan="3" class="empty">Читателей пока нет.</td></tr>';
        return;
    }

    body.innerHTML = state.readers.map(reader => `
        <tr>
            <td>${esc(reader.fullName)}</td>
            <td>${esc(reader.phone ?? '—')}</td>
            <td class="actions-cell">
                <button type="button" onclick="editReader(${reader.id})">Изменить</button>
                <button type="button" class="danger" onclick="deleteReader(${reader.id})">Удалить</button>
            </td>
        </tr>`).join('');
}

function editReader(readerId) {
    const reader = state.readers.find(item => item.id === readerId);
    if (!reader) {
        return;
    }

    state.editingReaderId = readerId;
    $('reader-name').value = reader.fullName;
    $('reader-phone').value = reader.phone ?? '';
    $('reader-save').textContent = 'Сохранить изменения';
}

function resetReaderForm() {
    state.editingReaderId = null;
    $('reader-form').reset();
    $('reader-save').textContent = 'Добавить читателя';
}

async function saveReader(event) {
    event.preventDefault();

    const payload = {
        fullName: $('reader-name').value.trim(),
        phone: $('reader-phone').value.trim() || null
    };

    try {
        if (state.editingReaderId) {
            await api(`/api/readers/${state.editingReaderId}`, { method: 'PUT', body: payload });
            showNotice('Читатель изменён.');
        } else {
            await api('/api/readers', { method: 'POST', body: payload });
            showNotice('Читатель добавлен.');
        }

        resetReaderForm();
        await loadReaders();
    } catch (error) {
        showError(error.message);
    }
}

async function deleteReader(readerId) {
    if (!window.confirm('Удалить читателя?')) {
        return;
    }

    try {
        await api(`/api/readers/${readerId}`, { method: 'DELETE' });
        await loadReaders();
        showNotice('Читатель удалён.');
    } catch (error) {
        showError(error.message);
    }
}

async function loadLoans() {
    state.loans = await api('/api/loans');
    renderLoans();
}

function renderLoans() {
    const filter = $('loan-filter').value;
    const visible = filter ? state.loans.filter(loan => loan.status === filter) : state.loans;
    const body = $('loans-body');

    if (visible.length === 0) {
        body.innerHTML = '<tr><td colspan="7" class="empty">Выдач с таким статусом нет.</td></tr>';
        return;
    }

    body.innerHTML = visible.map(loan => `
        <tr>
            <td>${esc(loan.bookTitle)}</td>
            <td>${esc(loan.readerName)}</td>
            <td>${esc(loan.employeeName)}</td>
            <td>${formatDate(loan.issuedAt)}</td>
            <td>${formatDate(loan.dueAt)}</td>
            <td>${esc({ Active: 'На руках', Overdue: 'Просрочена', Returned: 'Возвращена' }[loan.status] || loan.status)}</td>
            <td class="actions-cell">
                ${loan.returnedAt ? '' : `<button type="button" onclick="returnLoan(${loan.id})">Вернуть</button>`}
            </td>
        </tr>`).join('');
}

async function issueLoan(event) {
    event.preventDefault();

    const bookId = Number($('loan-book').value);
    const readerId = Number($('loan-reader').value);
    const employeeId = Number($('loan-employee').value);

    if (!bookId || !readerId || !employeeId) {
        showError('Выберите книгу, читателя и сотрудника.');
        return;
    }

    try {
        await api('/api/loans', {
            method: 'POST',
            body: { bookId, readerId, employeeId }
        });
        await Promise.all([loadLoans(), loadAllBooks(), loadCatalog()]);
        showNotice('Книга выдана.');
    } catch (error) {
        showError(error.message);
    }
}

async function returnLoan(loanId) {
    try {
        await api(`/api/loans/${loanId}/return`, { method: 'POST' });
        await Promise.all([loadLoans(), loadAllBooks(), loadCatalog()]);
        showNotice('Книга возвращена.');
    } catch (error) {
        showError(error.message);
    }
}

async function login(event) {
    event.preventDefault();
    clearMessages();

    try {
        const response = await api('/api/auth/login', {
            method: 'POST',
            body: {
                login: $('login-login').value.trim(),
                password: $('login-password').value
            }
        });
        setSession(response);
        await initApp(response.user);
    } catch (error) {
        showError(error.message);
    }
}

async function register(event) {
    event.preventDefault();
    clearMessages();

    try {
        const response = await api('/api/auth/register', {
            method: 'POST',
            body: {
                login: $('register-login').value.trim(),
                password: $('register-password').value,
                fullName: $('register-name').value.trim(),
                phone: $('register-phone').value.trim() || null
            }
        });
        setSession(response);
        await initApp(response.user);
        showNotice('Регистрация выполнена. Вы вошли как читатель.');
    } catch (error) {
        showError(error.message);
    }
}

async function logout() {
    try {
        await api('/api/auth/session', { method: 'DELETE' });
    } catch {
        // Сессия могла уже истечь — локальные данные всё равно очищаем.
    }

    clearSession();
    setAuthView();
    clearMessages();
    showNotice('Вы вышли из системы.');
}

async function restoreSession() {
    if (!state.token) {
        setAuthView();
        return;
    }

    try {
        const user = await api('/api/auth/me');
        setSession({ token: state.token, user });
        await initApp(user);
    } catch (error) {
        clearSession();
        setAuthView();
        showError(error.message);
    }
}

$('login-form').addEventListener('submit', login);
$('register-form').addEventListener('submit', register);
$('logout-button').addEventListener('click', logout);

$('nav').addEventListener('click', event => {
    const button = event.target.closest('button[data-view]');
    if (!button || button.hidden) {
        return;
    }

    guard(() => showView(button.dataset.view));
});

$('catalog-filter').addEventListener('submit', event => {
    event.preventDefault();
    guard(loadCatalog);
});

['catalog-genre', 'catalog-availability', 'catalog-sort', 'catalog-direction']
    .forEach(id => $(id).addEventListener('change', () => guard(loadCatalog)));

$('book-form').addEventListener('submit', saveBook);
$('book-clear').addEventListener('click', resetBookForm);
$('reader-form').addEventListener('submit', saveReader);
$('reader-clear').addEventListener('click', resetReaderForm);
$('loan-form').addEventListener('submit', issueLoan);
$('loan-filter').addEventListener('change', renderLoans);
$('checkout-button').addEventListener('click', checkout);

restoreSession();
