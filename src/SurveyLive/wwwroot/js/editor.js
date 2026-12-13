const questions = document.querySelector("#questions");
const addButton = document.querySelector("#add");
const template = questions.firstElementChild.cloneNode(true);

function renumber() {
  const groups = Array.from(questions.children);
  groups.forEach((group, i) => {
    group.querySelector("legend").textContent = "Въпрос " + (i + 1);
    group.querySelector("input").name = "Questions[" + i + "].Text";
    group.querySelector("textarea").name = "Questions[" + i + "].Options";
    group.querySelector(".remove").hidden = groups.length === 1;
  });
  addButton.disabled = groups.length >= 20;
}
addButton.addEventListener("click", () => {
  const next = template.cloneNode(true);
  next.querySelector("input").value = "";
  next.querySelector("textarea").value = "";
  questions.append(next);
  renumber();
  next.querySelector("input").focus();
});
questions.addEventListener("click", (event) => {
  if (!event.target.matches(".remove") || questions.children.length <= 1)
    return;
  event.target.closest("fieldset").remove();
  renumber();
  addButton.focus();
});
renumber();
