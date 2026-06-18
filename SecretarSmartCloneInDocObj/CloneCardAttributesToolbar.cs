using Ascon.Pilot.SDK;
using Ascon.Pilot.SDK.Menu;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Windows;
using System.IO;
using System.Reflection;
using System.Reactive.Linq;

namespace SecretarSmartCloneInDocObj.Common
{
    [Export(typeof(IMenu<ObjectsViewContext>))]
    public class CloneCardAttributesToolbar : IMenu<ObjectsViewContext>
    {
        private readonly IObjectModifier _modifier;
        private readonly IObjectsRepository _repository;

        private readonly string[] _allowedAttributes =
        {
            "reg_number", "in_date", "vid_doc", "sender",
            "send_meth", "code", "build_phase", "aup", "answer_to", "date_resolution"
        };

        [ImportingConstructor]
        public CloneCardAttributesToolbar(IObjectModifier modifier, IObjectsRepository repository)
        {
            _modifier = modifier;
            _repository = repository;
        }

        public void Build(IMenuBuilder builder, ObjectsViewContext context)
        {
            if (context.SelectedObjects.Count() != 1) return;
            var selected = context.SelectedObjects.First();
            if (selected.Type.Name != "in_doc") return;

            builder.AddItem("CloneCardCommand", 0)
                   .WithHeader("Создать по образцу")
                   .WithIcon(GetIconBytes("copyIndoc.svg"));
        }

        public void OnMenuItemClick(string name, ObjectsViewContext context)
        {
            if (name == "CloneCardCommand")
            {
                RunClone(context);
            }
        }

        private async void RunClone(ObjectsViewContext context)
        {
            var selected = context.SelectedObjects.FirstOrDefault();
            if (selected == null) return;

            try
            {
                // Получаем родительскую папку
                var parent = await _repository
                    .SubscribeObjects(new[] { selected.ParentId })
                    .FirstAsync();

                if (parent == null)
                {
                    MessageBox.Show("Не удалось найти родительскую папку.");
                    return;
                }

                Guid newObjectId = Guid.NewGuid();
                var builder = _modifier.Create(newObjectId, parent, selected.Type);

                // Перебираем атрибуты
                foreach (var attr in selected.Attributes)
                {
                    if (_allowedAttributes.Contains(attr.Key) && attr.Value != null)
                    {
                        object valueToSet = attr.Value;

                        // Логика инкремента номера (дробь)
                        if (attr.Key == "reg_number")
                        {
                            string originalRegNum = attr.Value.ToString();

                            if (!string.IsNullOrWhiteSpace(originalRegNum))
                            {
                                int slashIndex = originalRegNum.LastIndexOf('/');

                                if (slashIndex != -1 &&
                                    slashIndex < originalRegNum.Length - 1 &&
                                    int.TryParse(originalRegNum.Substring(slashIndex + 1), out int num))
                                {
                                    valueToSet = originalRegNum.Substring(0, slashIndex + 1) + (num + 1);
                                }
                                else
                                {
                                    valueToSet = originalRegNum + "/1";
                                }
                            }
                        }

                        builder.SetAttribute(attr.Key, (dynamic)valueToSet);
                    }
                }

                // Копируем связи
                foreach (var relation in selected.Relations)
                {
                    if (relation.Type == ObjectRelationType.Custom)
                    {
                        var relationId = Guid.NewGuid();

                        var relFromNew = new Relation
                        {
                            Id = relationId,
                            Type = relation.Type,
                            Name = relation.Name,
                            TargetId = relation.TargetId,
                            VersionId = relation.VersionId,
                            SourceRelationId = Guid.Empty 
                        };

                        var relFromTarget = new Relation
                        {
                            Id = relationId,
                            Type = relation.Type,
                            Name = relation.Name,
                            TargetId = newObjectId,
                            VersionId = DateTime.MinValue,
                            SourceRelationId = Guid.Empty 
                        };

                        _modifier.CreateLink(relFromNew, relFromTarget);
                    }
                }

                _modifier.Apply();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private byte[] GetIconBytes(string fileName)
        {
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                string resourceName = assembly.GetManifestResourceNames()
                                              .FirstOrDefault(n => n.EndsWith(fileName));
                if (resourceName == null) return null;

                using (Stream stream = assembly.GetManifestResourceStream(resourceName))
                using (MemoryStream ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }
    }

    public class Relation : IRelation
    {
        public Guid Id { get; set; }
        public Guid TargetId { get; set; }
        public ObjectRelationType Type { get; set; }
        public string Name { get; set; }
        public DateTime VersionId { get; set; }

        public Guid SourceRelationId { get; set; }
    }
}