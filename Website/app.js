// 一覧の URL をクリップボードに写す
const button = document.getElementById('copy-url');
const url = document.getElementById('listing-url');
if (button && url) {
  button.addEventListener('click', async () => {
    try {
      await navigator.clipboard.writeText(url.textContent.trim());
      button.textContent = 'コピーしました';
    } catch (e) {
      button.textContent = 'コピーできませんでした';
    }
  });
}
