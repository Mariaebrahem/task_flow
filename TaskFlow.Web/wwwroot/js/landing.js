(() => {
  const board = document.querySelector('#board');
  const taskDetails = board.querySelector('#sample-task-details');
  const cancelMove = window.bindCardMovement(board, {
    deck: board.querySelector('#lanes'),
    notice: board.querySelector('#announcement'),
    keyboardMovement: false,
    touchTap: openTaskDetails,
    move(card, lane, before) {
      lane.querySelector('.stack').insertBefore(card, before);
      for (const stage of board.querySelectorAll('.lane')) {
        stage.querySelector('.count').textContent = stage.querySelectorAll('.task').length;
      }
      return true;
    }
  });
  function openTaskDetails(card) {
    if (taskDetails.open) return;
    const lane = card.closest('.lane');
    taskDetails.querySelector('[data-task-reference]').textContent = card.querySelector('small').textContent;
    taskDetails.querySelector('[data-task-status]').textContent = lane.querySelector('h2').textContent;
    taskDetails.querySelector('#sample-task-title').textContent = card.querySelector('strong').textContent;
    taskDetails.querySelector('[data-task-description]').textContent = card.dataset.taskDescription;
    taskDetails.style.setProperty('--stage', getComputedStyle(lane).getPropertyValue('--stage'));
    taskDetails.showModal();
  }
  board.addEventListener('click', event => {
    const card = event.target.closest('button.task');
    if (card) openTaskDetails(card);
  });
  function route(hash, focus) {
    cancelMove();
    if (taskDetails.open) taskDetails.close();
    const onBoard = hash === '#board';
    const onWorkflow = hash === '#workflow';
    const onWorkMap = hash === '#work-map';
    const onPricing = hash === '#pricing';
    document.querySelector('#hero').hidden = onBoard;
    document.querySelector('#workflow').hidden = onBoard;
    document.querySelector('#work-map').hidden = onBoard;
    document.querySelector('#pricing').hidden = onBoard;
    board.hidden = !onBoard;
    document.body.classList.toggle('sample-open', onBoard);
    document.title = (onBoard ? 'Sample board' : 'Home') + ' · TaskFlow';
    document.querySelectorAll('.nav-segments a').forEach(link => {
      if (link.pathname === location.pathname && link.hash === hash) link.setAttribute('aria-current', onWorkflow || onWorkMap || onPricing ? 'location' : 'page');
      else link.removeAttribute('aria-current');
    });
    const activeSection = onWorkflow || onWorkMap || onPricing ? document.querySelector(hash) : null;
    const activeTitle = activeSection ? activeSection.querySelector('h2') : document.querySelector(onBoard ? '#board-title' : '#home-title');
    if (activeSection) {
      const reduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
      activeSection.scrollIntoView({block:'start',behavior:focus && !reduced ? 'smooth' : 'instant'});
    } else window.scrollTo({top:0,behavior:'instant'});
    if (focus && hash !== '#content') activeTitle.focus({preventScroll:true});
  }
  const followLocation = () => route(location.hash, true);
  window.addEventListener('popstate', followLocation);
  window.addEventListener('hashchange', followLocation);
  document.querySelectorAll('.landing a[href^="#"]').forEach(link => link.addEventListener('click', event => {
    if (link.getAttribute('href') === '#content') {
      event.preventDefault();
      document.querySelector(board.hidden ? '#home-title' : '#board-title').focus();
      return;
    }
    if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    const target = link.getAttribute('href');
    if (target !== location.hash) {
      try { history.pushState(null, '', target); } catch { location.hash = target; }
    }
    route(target, true);
  }));

  route(location.hash, false);
})();
