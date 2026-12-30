// For Desk.html only. The runner supplies the real sheet and reduced motion.
window.verifyDunGlow = async function verifyDunGlow() {
  'use strict';
  const byId = id => document.getElementById(id);
  if (typeof window.fixture !== 'function' || document.title !== 'DunGlow · 本地测试界面' ||
      !byId('root') || !document.querySelector('#root .test-label')) {
    return ['需要打开独立的 Desk.html 测试页'];
  }
  const errors = [];
  let count = 0, stage = '首页';
  const check = (pass, message) => {
    count++;
    if (!pass) errors.push(stage + ' · ' + message);
  };
  const close = (actual, expected) => Math.abs(actual - expected) < .005;
  const css = (node, pseudo) => getComputedStyle(node, pseudo);
  const strength = () => css(document.documentElement).getPropertyValue('--dg14-strength').trim();
  const alpha = style => {
    const channels = style.backgroundColor.match(/[\d.]+/g);
    return channels.length === 4 ? Number(channels[3]) : 1;
  };
  const hit = node => {
    const r = node.getBoundingClientRect();
    return r.width > 0 && r.height > 0 &&
      node.contains(document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2));
  };
  const click = id => {
    const node = byId(id);
    check(hit(node) && !node.disabled, id + ' 点击位置被遮挡或按钮不可用');
    node.click();
  };
  function checkWallpaper(level, light) {
    const paper = css(document.body, '::before');
    check(close(Number(strength()), level), '首页与阅读亮度切换错误');
    check(close(Number(paper.opacity), level * (light ? .83 : 1)), '背景实际不透明度不符');
    check(paper.content !== 'none' && paper.backgroundImage.includes('url('), '未绘制背景图片');
    check(css(document.body).isolation === 'isolate' && paper.zIndex === '-1' &&
      paper.position === 'fixed' && paper.pointerEvents === 'none', '壁纸必须位于内容后方并允许点击穿透');
    check(paper.animationName === 'none' && paper.transitionDuration === '0s', '减弱动态效果未生效');
    check(css(document.body).backgroundColor === (light ? 'rgb(245, 248, 252)' : 'rgb(15, 19, 27)'),
      '主题底色错误');
    for (const id of ['root', 'main', 'surfaceBacking']) {
      check(alpha(css(byId(id))) === 0, id + ' 仍有不透明底色');
    }
    const backing = css(byId('surfaceBacking'), '::before');
    check(backing.content !== 'none' && alpha(backing) === 0, '原生底板伪元素仍遮挡壁纸');
    const fade = byId('topFade');
    check(fade.contains(byId('editor')) && fade.offsetHeight > 0 && css(fade).visibility === 'visible' &&
      css(fade).opacity === '1' && hit(byId('editor')), '顶端渐变容器错误隐藏了正文或输入框');
  }
  function checkSettings(light) {
    const expected = light ? 'rgb(255, 255, 255)' : 'rgb(23, 24, 25)';
    check(!strength() && css(document.body, '::before').content === 'none', '设置页残留壁纸');
    check(css(byId('settingsPanel')).backgroundColor === expected &&
      css(document.body).backgroundColor === expected, '设置页原生主题色被改写');
  }
  // Keep a real subtree for selector matching without duplicate IDs or a [hidden] escape hatch.
  function cachedPage() {
    const page = byId('main').cloneNode(true);
    page.removeAttribute('id');
    page.querySelectorAll('[id]').forEach(node => node.removeAttribute('id'));
    page.style.display = 'none';
    return page;
  }
  try {
    await document.fonts.ready;
    const wide = innerWidth > 590;
    window.fixture('home', false, wide);
    checkWallpaper(.36, false);
    check(hit(byId('homeIcon')), '首页图标不可见');
    // Initial shell with a mark but no composer or optional role wrapper yet.
    const welcome = byId('welcome');
    const homeComposer = byId('composer');
    const icon = byId('homeIcon');
    const homeBrand = icon.parentElement;
    welcome.removeAttribute('role');
    homeComposer.hidden = true;
    check(close(Number(strength()), .36), '首页只绘制了图标时亮度错误');
    byId('sidebar').append(icon);
    check(!strength(), '旁栏的图标误触发了首页壁纸');
    homeBrand.prepend(icon);
    homeComposer.hidden = false;
    welcome.setAttribute('role', 'main');
    const editor = byId('editor');
    const chrome = byId('composerChrome');
    check(close(alpha(css(chrome)), .81), '输入框未聚焦时底色错误');
    click('editor');
    editor.focus();
    check(editor.isContentEditable && document.activeElement === editor &&
      close(alpha(css(chrome)), .91), '输入框无法聚焦或未增强底色');
    const typed = '本地输入 · 01:35';
    check(document.execCommand('insertText', false, typed) &&
      editor.textContent === typed && !byId('send').disabled, '本地编辑或 input 事件失效');
    const pasted = '\n第二行 · <本地示例>';
    const text = typed + pasted;
    // Synthetic clipboard only. Never access the operating system clipboard.
    const transfer = new DataTransfer();
    transfer.setData('text/plain', pasted);
    transfer.setData('text/html', '<b>不是纯文本</b>');
    editor.dispatchEvent(new ClipboardEvent('paste', { bubbles: true, cancelable: true, clipboardData: transfer }));
    check(editor.textContent === text && !editor.querySelector('b') && document.activeElement === editor,
      '粘贴多行文字后草稿或焦点错误');
    const oldHome = cachedPage();
    oldHome.dataset.appShellActivePage = 'false';

    stage = '侧栏';
    if (!wide) click('toggleSidebar');
    const rail = byId('sidebar');
    check(hit(byId('sideChat')), '侧栏无法显示');
    const solidRail = () => css(rail).backgroundImage === 'none' && alpha(css(rail)) === 1;
    check(wide ? css(rail).backgroundImage.includes('linear-gradient') : solidRail(), '侧栏底色与窗口布局不符');
    // A responsive shell may put its flag on the panel or a parent. Both
    // must retain native opaque paint, even when the wallpaper has zero blur.
    const nav = document.createElement('nav');
    nav.style.backgroundColor = 'rgb(26,29,32)';
    rail.append(nav);
    for (const field of ['appShellResponsiveSidebar', 'appShellDockingPeek']) {
      for (const owner of [rail,rail.parentElement]) {
        owner.dataset[field] = 'true';
        check(solidRail() && alpha(css(nav)) === 1, field + ' 浮层被改成了半透明背景');
        delete owner.dataset[field];
      }
    }
    nav.remove();
    const expanded = byId('main').clientWidth;
    click('toggleSidebar');
    check(rail.offsetWidth === 0 && byId('toggleSidebar').getAttribute('aria-expanded') === 'false' &&
      (!wide || byId('main').clientWidth > expanded), '收起侧栏后布局未恢复');
    check(byId('editor') === editor && editor.textContent === text, '收起侧栏丢失草稿');

    stage = '浅色首页';
    click('theme');
    checkWallpaper(.36, true);
    check(editor.textContent === text, '主题切换丢失草稿');
    click('send');
    check(byId('send').disabled && !editor.textContent && document.activeElement === editor &&
      byId('status').textContent === '本地测试，未发送', '本地提交后的状态或焦点错误');
    editor.blur();
    check(close(alpha(css(chrome)), .81), '输入框失焦后底色未恢复');

    stage = '浅色阅读';
    click('chat');
    checkWallpaper(.17, true);
    check(!editor.isConnected && close(alpha(css(byId('composerChrome'))), .91), '正文输入区未正确重建');
    byId('root').append(oldHome);
    stage = '缓存首页';
    checkWallpaper(.17, true);
    const active = byId('main');
    active.dataset.appShellActivePage = 'false';
    check(!strength(), '只剩非活动页面时旧首页仍触发壁纸');
    active.dataset.appShellActivePage = 'true';
    click('theme');

    stage = '深色阅读';
    checkWallpaper(.17, false);
    const scroll = byId('scroll');
    scroll.classList.remove('thread-scroll-container');
    check(close(Number(strength()), .17) && css(document.body, '::before').backgroundImage.includes('url('),
      '只有聊天输入区标志时未保留阅读壁纸');
    byId('composer').hidden = true;
    check(!strength(), '隐藏的聊天输入区仍触发壁纸');
    byId('composer').hidden = false;
    scroll.classList.add('thread-scroll-container');
    const workspace = active.closest('[data-app-shell-workspace="true"]');
    workspace.style.backgroundColor = 'rgb(23, 24, 25)';
    check(alpha(css(workspace)) === 0, '工作区实色底板遮挡了壁纸');
    workspace.style.removeProperty('background-color');
    const panel = byId('sampleCode').closest('.code-panel');
    check(css(panel).backgroundColor === 'rgb(16, 18, 21)' &&
      css(byId('markdown')).color === 'rgb(243, 244, 245)', '代码底色或正文前景被改写');
    // Add only local example text on tall desktops where the entire thread would fit.
    if (scroll.scrollHeight <= scroll.clientHeight) {
      const extra = document.createElement('pre');
      extra.textContent = byId('sampleCode').textContent.repeat(Math.ceil(scroll.clientHeight / 100) + 1);
      byId('threadEnd').before(extra);
    }
    const y = byId('editor').getBoundingClientRect().top;
    scroll.scrollTop = scroll.scrollHeight;
    check(scroll.scrollTop > 0 && hit(byId('threadEnd')) &&
      byId('editor').getBoundingClientRect().top === y, '阅读区不能独立滚动到底部');
    const oldThread = cachedPage();
    click('settings');
    stage = '设置';
    checkSettings(false);
    // Simulate a settings panel layered over a still-mounted active conversation.
    byId('root').append(oldThread);
    checkSettings(false);
    click('light');
    checkSettings(true);
    click('back');
    stage = '返回与重建';
    checkWallpaper(.17, true);
    const previous = byId('editor');
    window.fixture('home', false, wide);
    checkWallpaper(.36, false);
    click('editor');
    byId('editor').focus();
    check(!previous.isConnected && byId('editor') === document.activeElement, '重建后输入框无法聚焦');
  } catch (error) {
    errors.push(stage + ' · ' + error.message);
  } finally {
    window.fixture('home', false, innerWidth > 590);
    console.log('DunGlow Desk · ' + count + ' 项检查，' + errors.length + ' 个问题');
  }
  return errors;
};
