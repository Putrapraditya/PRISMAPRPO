// File: Attributes/RequiredIfAttribute.cs

using System;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace PRPO.Attributes // Sesuaikan namespace proyek kamu
{
    [AttributeUsage(AttributeTargets.Property, AllowMultiple = false)]
    public class RequiredIfAttribute : ValidationAttribute, IClientModelValidator
    {
        private readonly string _propertyName;
        private readonly object[] _targetValues;

        public RequiredIfAttribute(string propertyName, params object[] targetValues)
        {
            _propertyName = propertyName;
            _targetValues = targetValues;
        }

        protected override ValidationResult IsValid(object value, ValidationContext validationContext)
        {
            var instance = validationContext.ObjectInstance;
            var type = instance.GetType();
            var property = type.GetProperty(_propertyName);
            if (property == null)
                throw new ArgumentException("Property tidak ditemukan");

            var propertyValue = property.GetValue(instance, null);

            foreach (var target in _targetValues)
            {
                if (propertyValue?.ToString() == target?.ToString())
                {
                    if (value == null || string.IsNullOrWhiteSpace(value as string))
                    {
                        return new ValidationResult(ErrorMessage);
                    }
                }
            }

            return ValidationResult.Success;
        }

        public void AddValidation(ClientModelValidationContext context)
        {
            context.Attributes["data-val-requiredif"] = ErrorMessage;
            context.Attributes["data-val-requiredif-property"] = _propertyName;
            context.Attributes["data-val-requiredif-value"] = string.Join(",", _targetValues);
        }
    }
}