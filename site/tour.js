const links = document.querySelectorAll('.tabs a');
const shot = document.querySelector('#shot');
for (const link of links) {
  link.addEventListener('click', event => {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || event.button) return;
    event.preventDefault();
    for (const other of links) other.removeAttribute('aria-current');
    link.setAttribute('aria-current', 'true');
    shot.src = link.href;
    shot.alt = link.dataset.alt;
    document.querySelector('#zoom').href = link.href;
    document.querySelector('figcaption').textContent =
      link.textContent + ' · Sample data · Select the image to enlarge';
  });
}
