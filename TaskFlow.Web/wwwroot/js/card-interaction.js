window.bindCardMovement = function (board, {deck, notice, move, keyboardMovement = true, touchTap}) {
  const lanes = [...board.querySelectorAll('.lane')];
  const scrollArea = deck.closest(".signed-in-app .app-content");
  const marker = document.createElement('div');
  marker.className = 'marker';
  marker.setAttribute('aria-hidden', 'true');
  let gesture = null;
  let drag = null;
  let frame = 0;

  const title = card => card.querySelector('strong, h6').textContent.trim();
  const remainingCards = lane => [...lane.querySelectorAll('.task')].filter(card => card !== drag?.card);
  const laneName = lane => lane.querySelector('h2').textContent;
  function announce(message) { notice.textContent = message; }
  function showSlot(lane, before = null) {
    if (drag.lane === lane && drag.before === before) return;
    drag.lane?.classList.remove('target');
    marker.remove();
    drag.lane = lane;
    drag.before = before;
    if (lane) {
      lane.classList.add('target');
      lane.querySelector('.stack').insertBefore(marker, before);
    }
  }
  function startDrag(card, mode) {
    drag = {card, mode, lane:null, before:null, ghost:null};
    card.classList.add('picked');
    document.body.classList.add('moving');
    announce('Picked up ' + title(card) + '.');
  }
  function clearDrag(commit) {
    cancelAnimationFrame(frame);
    frame = 0;
    if (drag) {
      const {card, lane, before, ghost} = drag;

      marker.remove();
      ghost?.remove();
      lane?.classList.remove('target');
      card.classList.remove('picked');
      document.body.classList.remove('moving');

      if (commit && lane) {
        const position = before ? remainingCards(lane).indexOf(before) + 1 : remainingCards(lane).length + 1;
        Promise.resolve(move(card, lane, before)).then(saved => {
          if (saved) announce(title(card) + ' placed in ' + laneName(lane) + ', position ' + position + '.');
        });
      } else announce('Move cancelled. ' + title(card) + ' is in its original position.');
      card.focus({preventScroll:true});
      drag = null;
    }
    const {captureTarget, id} = gesture ?? {};
    gesture = null;
    if (captureTarget?.hasPointerCapture(id)) captureTarget.releasePointerCapture(id);
  }
  function pointerTarget() {
    const hit = document.elementFromPoint(gesture.x, gesture.y);
    const lane = hit?.closest('.lane');
    if (!lane || !deck.contains(lane)) { showSlot(null); return; }
    const before = remainingCards(lane).find(card => {
      const rect = card.getBoundingClientRect();
      return gesture.y < rect.top + rect.height / 2;
    });
    showSlot(lane, before || null);
  }
  function drawGhost() {
    const x = gesture.x - gesture.gripX, y = gesture.y - gesture.gripY;
    drag.ghost.style.transform = 'translate3d(' + x + 'px,' + y + 'px,0) rotate(-2deg)';
  }
  function scrollAtEdge() {
    if (!gesture || !drag) return;
    const edge = 65;
    const viewport = scrollArea?.getBoundingClientRect();
    const top = viewport?.top ?? 0;
    const bottom = viewport?.bottom ?? innerHeight;
    let speed = 0;
    if (gesture.y < top + edge) speed = -Math.ceil((top + edge - gesture.y) / 4);
    else if (gesture.y > bottom - edge) speed = Math.ceil((gesture.y - bottom + edge) / 4);
    const bounds = deck.getBoundingClientRect();
    const previousX = deck.scrollLeft;
    if (deck.scrollWidth > deck.clientWidth && gesture.x > bounds.right - 35) deck.scrollLeft += 8;
    if (deck.scrollWidth > deck.clientWidth && gesture.x < bounds.left + 35) deck.scrollLeft -= 8;
    if (speed) (scrollArea || window).scrollBy({ top: speed, behavior: 'instant' });
    if (speed || deck.scrollLeft !== previousX) pointerTarget();
    frame = requestAnimationFrame(scrollAtEdge);
  }
  let suppressClick = false;
  deck.addEventListener('dragstart', event => {
    if (event.target.closest('.task')) event.preventDefault();
  });
  deck.addEventListener('click', event => {
    if (suppressClick && event.detail !== 0) {
      event.preventDefault();
      event.stopPropagation();
      suppressClick = false;
    }
  }, true);
  deck.addEventListener('pointerdown', event => {
    const card = event.target.closest('.task');
    if (event.target.closest('input, select, textarea, button:not(.task)') || deck.hasAttribute('aria-busy')) return;
    if (!card || gesture || drag || !event.isPrimary || event.button !== 0) return;
    suppressClick = false;
    const rect = card.getBoundingClientRect();
    card.focus({preventScroll:true});
    gesture = {id:event.pointerId, card, captureTarget:event.target, startX:event.clientX, startY:event.clientY,
      x:event.clientX, y:event.clientY, gripX:event.clientX-rect.left, gripY:event.clientY-rect.top, width:rect.width};
    event.target.setPointerCapture(event.pointerId);
  });
  deck.addEventListener('pointermove', event => {
    if (!gesture || event.pointerId !== gesture.id) return;
    gesture.x = event.clientX;
    gesture.y = event.clientY;
    if (!drag) {
      if (Math.hypot(gesture.x-gesture.startX, gesture.y-gesture.startY) < 4) return;
      suppressClick = true;
      startDrag(gesture.card, 'pointer');
      const ghost = gesture.card.cloneNode(true);
      ghost.removeAttribute('id');
      ghost.removeAttribute('data-id');
      ghost.classList.remove('picked');
      ghost.classList.add('ghost');
      ghost.style.borderInlineStartColor = getComputedStyle(gesture.card).borderInlineStartColor;
      ghost.tabIndex = -1;
      ghost.setAttribute('aria-hidden', 'true');
      ghost.style.width = gesture.width + 'px';
      ghost.inert = true;
      ghost.querySelectorAll("[id]").forEach(node => node.removeAttribute("id"));
      document.body.appendChild(ghost);
      drag.ghost = ghost;
      frame = requestAnimationFrame(scrollAtEdge);
    }
    drawGhost();
    pointerTarget();
  });
  deck.addEventListener('pointerup', event => {
    if (!gesture || event.pointerId !== gesture.id) return;
    const tappedCard = !drag && event.pointerType === 'touch' ? gesture.card : null;
    if (drag) { gesture.x = event.clientX; gesture.y = event.clientY; pointerTarget(); }
    clearDrag(true);
    if (tappedCard && touchTap) {
      suppressClick = true;
      touchTap(tappedCard);
    }
  });
  ['pointercancel','lostpointercapture'].forEach(type => deck.addEventListener(type, event => {
    if (event.pointerId === gesture?.id) clearDrag(false);
  }));
  window.addEventListener('blur', () => clearDrag(false));
  document.addEventListener('keydown', event => {
    if (event.key === 'Escape' && (gesture || drag)) { event.preventDefault(); clearDrag(false); return; }
    if (!keyboardMovement || gesture) return;
    const card = event.target.closest('.task');
    if (!card || !deck.contains(card)) return;
    if (event.target !== card || deck.hasAttribute('aria-busy')) return;
    const pick = event.key === ' ' || event.key === 'Enter';
    if (pick) {
      event.preventDefault();
      if (event.repeat) return;
      if (drag) clearDrag(true);
      else {
        const lane = card.closest('.lane');
        startDrag(card,'keyboard');
        showSlot(lane, card.nextElementSibling?.matches('.task') ? card.nextElementSibling : null);
      }
      return;
    }
    if (!drag || drag.mode !== 'keyboard') return;
    if (event.key === 'Tab') { clearDrag(false); return; }
    if (!['ArrowLeft','ArrowRight','ArrowUp','ArrowDown','Home','End'].includes(event.key)) return;
    event.preventDefault();
    let lane = drag.lane;
    let cards = remainingCards(lane);
    let slot = drag.before ? cards.indexOf(drag.before) : cards.length;
    if (event.key === 'ArrowLeft' || event.key === 'ArrowRight') {
      const delta = event.key === 'ArrowLeft' ? -1 : 1;
      lane = lanes[Math.max(0,Math.min(lanes.length-1,lanes.indexOf(lane)+delta))];
      cards = remainingCards(lane);
    } else if (event.key === 'Home') slot=0;
    else if (event.key === 'End') slot=cards.length;
    else slot += event.key === 'ArrowUp' ? -1 : 1;
    slot = Math.max(0, Math.min(cards.length,slot));
    showSlot(lane, cards[slot] || null);
    marker.scrollIntoView({block:'nearest'});
    announce(laneName(lane) + ', position ' + (slot + 1) + '.');
  });

  return () => clearDrag(false);
};
